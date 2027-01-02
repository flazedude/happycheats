// Read-only home LAN mirror. Every public file is identified by the original
// signed GitHub metadata. No credentials or private signing material are used.
package main

import (
	"archive/zip"
	"bytes"
	"crypto"
	"crypto/rsa"
	"crypto/sha256"
	"crypto/tls"
	"crypto/x509"
	"encoding/hex"
	"encoding/json"
	"encoding/pem"
	"errors"
	"flag"
	"fmt"
	"io"
	"log"
	"net"
	"net/http"
	"os"
	"path/filepath"
	"regexp"
	"strconv"
	"strings"
	"sync"
	"time"
)

const repo = "flazedude/happycheats"
const releases = "https://github.com/" + repo + "/releases/"
const catalog = "https://raw.githubusercontent.com/" + repo + "/cheat-feed/cheats.json"
const maxFeed = 524288

var (
	semver = regexp.MustCompile(`^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$`)
	gameID = regexp.MustCompile(`^[a-z0-9]+(-[a-z0-9]+)*$`)
	digest = regexp.MustCompile("^[a-f0-9]{64}$")
	commit = regexp.MustCompile("^[a-f0-9]{40}$")
)

type asset struct {
	Name, Sha256 string
	Size         int64
}
type entry struct {
	ID, Version, PackageURL, Sha256, SourceCommit, MinimumClientVersion, Assembly, ModuleType string
	PackageSize, ContractVersion                                                              int64
}
type signed struct {
	SchemaVersion                                            int
	Channel, Repository, Commit, Version, PackageURL, Sha256 string
	PackageSize, Revision                                    int64
	Games                                                    []entry
	Assets                                                   []asset
}
type mirror struct {
	key    *rsa.PublicKey
	root   string
	lan    []string
	web    *http.Client
	mu     sync.RWMutex
	active map[string]string
}

func verify(raw []byte, key *rsa.PublicKey) (signed, error) {
	var env struct{ Payload, Signature []byte }
	var v signed
	if len(raw) > maxFeed || json.Unmarshal(raw, &env) != nil || len(env.Payload) == 0 {
		return v, errors.New("invalid signed envelope")
	}
	h := sha256.Sum256(env.Payload)
	if err := rsa.VerifyPKCS1v15(key, crypto.SHA256, h[:], env.Signature); err != nil {
		return v, err
	}
	if json.Unmarshal(env.Payload, &v) != nil || v.Channel != "stable" || v.SchemaVersion != 1 {
		return v, errors.New("invalid schema or channel")
	}
	return v, nil
}

func versionOrder(a, b string) int {
	x, y := strings.Split(a, "."), strings.Split(b, ".")
	for i := range x {
		if len(x[i]) != len(y[i]) {
			return len(x[i]) - len(y[i])
		}
		if c := strings.Compare(x[i], y[i]); c != 0 {
			return c
		}
	}
	return 0
}

func trainerFiles(c signed) ([]asset, error) {
	if c.Revision < 1 || len(c.Games) < 1 || len(c.Games) > 200 {
		return nil, errors.New("invalid catalog")
	}
	var files []asset
	seen := map[string]bool{}
	for _, g := range c.Games {
		tag := "cheat-" + g.ID + "-" + g.Version
		name := "HappyCheats-" + tag + ".zip"
		if !gameID.MatchString(g.ID) || len(g.ID) > 80 || seen[g.ID] || !semver.MatchString(g.Version) || !semver.MatchString(g.MinimumClientVersion) || g.ContractVersion < 1 || !commit.MatchString(g.SourceCommit) || g.Assembly != "lib/HappyCheats.Core.dll" || g.PackageURL != releases+"download/"+tag+"/"+name {
			return nil, errors.New("invalid trainer identity")
		}
		seen[g.ID] = true
		files = append(files, asset{name, g.Sha256, g.PackageSize})
	}
	return files, nil
}

func advance(old, next signed) error {
	if next.Revision <= old.Revision {
		return errors.New("obsolete or conflicting catalog")
	}
	for _, prev := range old.Games {
		found := false
		for _, g := range next.Games {
			if g.ID != prev.ID {
				continue
			}
			if versionOrder(g.Version, prev.Version) < 0 || (g.Version == prev.Version && g != prev) {
				return errors.New("trainer downgrade or substitution")
			}
			found = true
		}
		if !found {
			return errors.New("missing previous trainer")
		}
	}
	return nil
}

func clientFiles(proof, feed signed, raw []byte) ([]asset, error) {
	v := proof.Version
	name := "HappyCheats-" + v + "-win-x64.zip"
	if !semver.MatchString(v) || proof.Repository != repo || !commit.MatchString(proof.Commit) || feed.Version != v || feed.PackageURL != releases+"download/v"+v+"/"+name {
		return nil, errors.New("invalid client identity")
	}
	files := map[string]asset{}
	for _, a := range proof.Assets {
		if _, ok := files[a.Name]; ok {
			return nil, errors.New("duplicate release asset")
		}
		files[a.Name] = a
	}
	hash := sha256.Sum256(raw)
	if files["latest.json"] != (asset{"latest.json", fmt.Sprintf("%x", hash), int64(len(raw))}) || files[name] != (asset{name, feed.Sha256, feed.PackageSize}) || files["HappyCheats.exe"].Sha256 != files["HappyCheats-"+v+".exe"].Sha256 {
		return nil, errors.New("signed mirror and client mismatch")
	}
	return []asset{files[name], files["HappyCheats.exe"]}, nil
}

func validSource(path string, proof signed) error {
	z, err := zip.OpenReader(path)
	if err != nil {
		return err
	}
	defer z.Close()
	count := 0
	for _, f := range z.File {
		if f.Name != "HappyCheats/release-source.json" {
			continue
		}
		count++
		if f.UncompressedSize64 > 4096 {
			return errors.New("oversized client source record")
		}
		r, err := f.Open()
		if err != nil {
			return err
		}
		b, err := io.ReadAll(io.LimitReader(r, 4097))
		r.Close()
		var src struct{ Commit, Version string }
		if err != nil || json.Unmarshal(b, &src) != nil || src.Commit != proof.Commit || src.Version != proof.Version {
			return errors.New("client source mismatch")
		}
	}
	if count != 1 {
		return errors.New("client source record missing or duplicated")
	}
	return nil
}

func fetchMetadata(client *http.Client, url string) ([]byte, error) {
	resp, err := client.Get(url)
	if err != nil {
		return nil, err
	}
	defer resp.Body.Close()
	if resp.StatusCode != 200 {
		return nil, fmt.Errorf("metadata HTTP %d", resp.StatusCode)
	}
	return io.ReadAll(io.LimitReader(resp.Body, maxFeed+1))
}

func (m *mirror) metadata(url string) ([]byte, signed, error) {
	client := *m.web
	var peers []string
	if url == catalog {
		peers = m.lan
		// Don't spend the archive download timeout waiting for a small catalog.
		if client.Timeout == 0 || client.Timeout > time.Minute {
			client.Timeout = time.Minute
		}
	}
	for {
		raw, err := fetchMetadata(&client, url)
		if err == nil {
			// An invalid signed response is terminal, even if another peer is available.
			v, err := verify(raw, m.key)
			return raw, v, err
		}
		var certErr *tls.CertificateVerificationError
		if len(peers) == 0 || errors.As(err, &certErr) || errors.Is(err, io.ErrUnexpectedEOF) {
			return nil, signed{}, err
		}
		url, peers = peers[0]+"cheats.json", peers[1:]
		log.Printf("trainer catalog unavailable (%v), trying %s", err, url)
	}
}

// The archive cache is content addressed. Never substitute bytes on integrity failure.
func (m *mirror) materialize(a asset, url string, online bool) (string, error) {
	if !digest.MatchString(a.Sha256) || a.Size < 1 || a.Size > 2<<30 || a.Name == "" {
		return "", errors.New("invalid asset metadata")
	}
	path := filepath.Join(m.root, a.Sha256)
	f, err := os.Open(path)
	if err == nil {
		defer f.Close()
		if !matches(f, io.Discard, a) {
			return "", fmt.Errorf("cache integrity failure for %s", a.Name)
		}
		return path, nil
	}
	if !os.IsNotExist(err) || !online {
		return "", err
	}
	var sources []string
	for _, base := range m.lan {
		sources = append(sources, base+a.Name)
	}
	sources = append(sources, url)
	for _, src := range sources {
		resp, err := m.web.Get(src)
		if err != nil {
			continue
		}
		if resp.StatusCode != 200 {
			resp.Body.Close()
			continue
		}
		tmp, err := os.CreateTemp(m.root, "incoming-*")
		if err != nil {
			resp.Body.Close()
			return "", err
		}
		defer os.Remove(tmp.Name())
		ok := matches(resp.Body, tmp, a)
		resp.Body.Close()
		err = tmp.Close()
		if err != nil {
			return "", err
		}
		if !ok {
			return "", fmt.Errorf("download integrity failure for %s", a.Name)
		}
		if err = os.Rename(tmp.Name(), path); err != nil {
			return "", err
		}
		return path, nil
	}
	return "", fmt.Errorf("could not download %s", a.Name)
}

func matches(in io.Reader, out io.Writer, a asset) bool {
	h := sha256.New()
	n, err := io.Copy(io.MultiWriter(out, h), io.LimitReader(in, a.Size+1))
	return err == nil && n == a.Size && hex.EncodeToString(h.Sum(nil)) == a.Sha256
}

func (m *mirror) activate(track string, active map[string]string, state []byte) error {
	// Single-file commit. A crash before this rename leaves the previous feed usable.
	if state != nil {
		dest := filepath.Join(m.root, track)
		if err := os.WriteFile(dest+".tmp", state, 0600); err != nil {
			return err
		}
		if err := os.Rename(dest+".tmp", dest); err != nil {
			return err
		}
	}
	m.mu.Lock()
	defer m.mu.Unlock()
	for name, path := range active {
		m.active[name] = path
	}
	return nil
}

func (m *mirror) refresh(cheats, online bool) error {
	track := "client"
	url := releases + "latest/download/mirror.json"
	if cheats {
		track = "trainers"
		url = catalog
	}
	old, err := os.ReadFile(filepath.Join(m.root, track))
	var prev signed
	if err == nil {
		prev, err = verify(old, m.key)
		if err != nil {
			return err
		}
	} else if !os.IsNotExist(err) || !online {
		return err
	}
	raw, v := old, prev
	if online {
		raw, v, err = m.metadata(url)
		if err != nil {
			return err
		}
		if bytes.Equal(raw, old) {
			// A missing file may have prevented recovery at startup.
			current := "latest.json"
			if cheats {
				current = "cheats.json"
			}
			m.mu.RLock()
			ready := m.active[current] != ""
			m.mu.RUnlock()
			if ready {
				return nil
			}
			old = nil // Identical signed state can be materialized again.
		}
	}
	active := map[string]string{}
	var feed []byte
	var name string
	if cheats {
		files, err := trainerFiles(v)
		if err != nil {
			return err
		}
		if online && old != nil {
			if err = advance(prev, v); err != nil {
				return err
			}
		}
		for i, a := range files {
			path, err := m.materialize(a, v.Games[i].PackageURL, online)
			if err != nil {
				return err
			}
			active[a.Name] = path
		}
		feed = raw
		name = "cheats.json"
	} else {
		if !semver.MatchString(v.Version) || v.Repository != repo {
			return errors.New("invalid release")
		}
		if online && old != nil && versionOrder(v.Version, prev.Version) <= 0 {
			return errors.New("obsolete or conflicting client")
		}
		prefix := releases + "download/v" + v.Version + "/"
		var latest signed
		if online {
			feed, latest, err = m.metadata(prefix + "latest.json")
		} else {
			feed, err = os.ReadFile(filepath.Join(m.root, "feed-"+v.Version))
			if err == nil {
				latest, err = verify(feed, m.key)
			}
		}
		if err != nil {
			return err
		}
		files, err := clientFiles(v, latest, feed)
		if err != nil {
			return err
		}
		for _, a := range files {
			path, err := m.materialize(a, prefix+a.Name, online)
			if err != nil {
				return err
			}
			if strings.HasSuffix(a.Name, ".zip") {
				if err = validSource(path, v); err != nil {
					return err
				}
			}
			active[a.Name] = path
		}
		name = "latest.json"
	}
	id := v.Version
	if cheats {
		id = strconv.FormatInt(v.Revision, 10)
	}
	feedPath := filepath.Join(m.root, "feed-"+id)
	if online {
		if err = os.WriteFile(feedPath+".tmp", feed, 0600); err != nil {
			return err
		}
		if err = os.Rename(feedPath+".tmp", feedPath); err != nil {
			return err
		}
	} else {
		saved, err := os.ReadFile(feedPath)
		if err != nil || !bytes.Equal(saved, feed) {
			return errors.New("saved feed mismatch")
		}
		raw = nil
	}
	active[name] = feedPath
	if err = m.activate(track, active, raw); err != nil {
		return err
	}
	log.Printf("verified %s %s", track, id)
	return nil
}

func (m *mirror) ServeHTTP(w http.ResponseWriter, r *http.Request) {
	host, _, _ := net.SplitHostPort(r.RemoteAddr)
	ip := net.ParseIP(host)
	if !ip.IsLoopback() && !(ip.To4() != nil && strings.HasPrefix(host, "192.168.2.")) {
		http.Error(w, "LAN only", 403)
		return
	}
	if r.Method != "GET" && r.Method != "HEAD" {
		http.Error(w, "read only", 405)
		return
	}
	if r.URL.Path == "/health" {
		m.mu.RLock()
		ready := m.active["latest.json"] != "" && m.active["cheats.json"] != ""
		m.mu.RUnlock()
		if !ready {
			http.Error(w, "syncing", 503)
			return
		}
		fmt.Fprintln(w, "ok")
		return
	}
	name, ok := strings.CutPrefix(r.URL.Path, "/happycheats/")
	m.mu.RLock()
	path := m.active[name]
	m.mu.RUnlock()
	if !ok || path == "" {
		http.NotFound(w, r)
		return
	}
	f, err := os.Open(path)
	if err != nil {
		http.NotFound(w, r)
		return
	}
	defer f.Close()
	stat, err := f.Stat()
	if err != nil {
		http.NotFound(w, r)
		return
	}
	w.Header().Set("Cache-Control", "no-cache, must-revalidate")
	if strings.HasSuffix(name, ".zip") {
		w.Header().Set("Cache-Control", "public, max-age=31536000, immutable")
	}
	w.Header().Set("Content-Type", "application/octet-stream")
	if strings.HasSuffix(name, ".json") {
		w.Header().Set("Content-Type", "application/json")
	}
	http.ServeContent(w, r, name, stat.ModTime(), f)
}

func main() {
	root := flag.String("root", "/data", "private volume")
	public := flag.String("public-key", "/public.pem", "trusted public key")
	listen := flag.String("listen", ":17845", "listen address")
	lan := flag.String("peers", "", "optional LAN mirrors, comma-separated IPv4 addresses")
	flag.Parse()
	data, err := os.ReadFile(*public)
	if err != nil {
		log.Fatal(err)
	}
	block, _ := pem.Decode(data)
	if block == nil {
		log.Fatal("invalid public key")
	}
	parsed, err := x509.ParsePKIXPublicKey(block.Bytes)
	if err != nil {
		log.Fatal(err)
	}
	key, ok := parsed.(*rsa.PublicKey)
	if !ok {
		log.Fatal("expected RSA public key")
	}
	if err = os.MkdirAll(*root, 0700); err != nil {
		log.Fatal(err)
	}
	web := &http.Client{Timeout: 15 * time.Minute, Transport: &http.Transport{
		DialContext: (&net.Dialer{Timeout: 6 * time.Second}).DialContext, ResponseHeaderTimeout: 40 * time.Second,
	}, CheckRedirect: func(req *http.Request, via []*http.Request) error {
		if len(via) >= 8 || via[0].URL.Scheme != "https" || req.URL.Scheme != "https" {
			return http.ErrUseLastResponse
		}
		return nil
	}}
	m := &mirror{key: key, root: *root, web: web, active: map[string]string{}}
	for _, ip := range strings.Split(*lan, ",") {
		if ip == "" {
			continue
		}
		if net.ParseIP(ip).To4() == nil || !strings.HasPrefix(ip, "192.168.2.") {
			log.Fatal("invalid LAN peer")
		}
		m.lan = append(m.lan, "http://"+ip+":17845/happycheats/")
	}
	for _, track := range []bool{true, false} {
		go func(cheats bool) {
			if err := m.refresh(cheats, false); err != nil && !os.IsNotExist(err) {
				log.Printf("recovery: %v", err)
			}
			for {
				if err := m.refresh(cheats, true); err != nil {
					log.Printf("refresh (trainers=%t): %v", cheats, err)
				}
				time.Sleep(5 * time.Minute)
			}
		}(track)
	}
	server := &http.Server{Addr: *listen, Handler: m, ReadHeaderTimeout: 5 * time.Second, IdleTimeout: 45 * time.Second, WriteTimeout: 15 * time.Minute, MaxHeaderBytes: 16384}
	log.Fatal(server.ListenAndServe())
}
