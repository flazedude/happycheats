package main

import (
	"archive/zip"
	"bytes"
	"crypto"
	"crypto/rand"
	"crypto/rsa"
	"crypto/sha256"
	"encoding/json"
	"fmt"
	"io"
	"net/http"
	"net/http/httptest"
	"os"
	"path/filepath"
	"slices"
	"strings"
	"testing"
)

// A closed transport: even unknown URLs never reach the network.
type fixtureOrigin struct {
	files    map[string][]byte
	requests []string
}

func (o *fixtureOrigin) RoundTrip(r *http.Request) (*http.Response, error) {
	url := r.URL.String()
	o.requests = append(o.requests, url)
	body, ok := o.files[url]
	if !ok {
		return nil, fmt.Errorf("unexpected fixture URL %s", url)
	}
	return &http.Response{StatusCode: 200, Request: r, Body: io.NopCloser(bytes.NewReader(body))}, nil
}

func fixture(t *testing.T) (*mirror, *fixtureOrigin, func(signed) []byte) {
	t.Helper()
	key, err := rsa.GenerateKey(rand.Reader, 2048)
	if err != nil {
		t.Fatal(err)
	}
	o := &fixtureOrigin{files: map[string][]byte{}}
	m := &mirror{key: &key.PublicKey, root: t.TempDir(), web: &http.Client{Transport: o}, active: map[string]string{}}
	sign := func(v signed) []byte {
		t.Helper()
		v.SchemaVersion = 1
		if v.Channel == "" {
			v.Channel = "stable"
		}
		payload, err := json.Marshal(v)
		if err != nil {
			t.Fatal(err)
		}
		sum := sha256.Sum256(payload)
		sig, err := rsa.SignPKCS1v15(rand.Reader, key, crypto.SHA256, sum[:])
		if err != nil {
			t.Fatal(err)
		}
		raw, err := json.Marshal(map[string][]byte{"payload": payload, "signature": sig})
		if err != nil {
			t.Fatal(err)
		}
		return raw
	}
	return m, o, sign
}

func describe(name string, b []byte) asset {
	return asset{name, fmt.Sprintf("%x", sha256.Sum256(b)), int64(len(b))}
}

func trainer(id, version string, b []byte) entry {
	tag := "cheat-" + id + "-" + version
	file := describe("HappyCheats-"+tag+".zip", b)
	return entry{ID: id, Version: version, PackageURL: releases + "download/" + tag + "/" + file.Name,
		PackageSize: file.Size, Sha256: file.Sha256, ContractVersion: 1, SourceCommit: strings.Repeat("a", 40),
		MinimumClientVersion: "0.3.70", Assembly: "lib/HappyCheats.Core.dll", ModuleType: "HappyCheats.Core.FixtureModule"}
}

func TestSignedCatalog(t *testing.T) {
	m, _, sign := fixture(t)
	old := trainer("sample", "1.0.9", []byte("old"))
	next := trainer("sample", "1.0.10", []byte("new"))
	added := trainer("another", "1.0.0", []byte("another"))
	prev := signed{Revision: 7, Games: []entry{old}}
	raw := sign(prev)
	v, err := verify(raw, m.key)
	if err != nil || v.Revision != 7 || len(v.Games) != 1 || v.Games[0] != old {
		t.Fatalf("valid signed catalog: %v", err)
	}
	var env map[string][]byte
	if err := json.Unmarshal(raw, &env); err != nil {
		t.Fatal(err)
	}
	env["payload"] = bytes.Replace(env["payload"], []byte("1.0.9"), []byte("1.0.8"), 1)
	altered, err := json.Marshal(env)
	if err != nil {
		t.Fatal(err)
	}
	for _, bad := range [][]byte{altered, sign(signed{Channel: "preview"}), []byte("{}"), make([]byte, maxFeed+1)} {
		if _, err := verify(bad, m.key); err == nil {
			t.Fatal("accepted invalid metadata")
		}
	}
	if err := advance(prev, signed{Revision: 8, Games: []entry{added, next}}); err != nil {
		t.Fatal(err)
	}
	substituted := old
	substituted.SourceCommit = strings.Repeat("b", 40)
	for label, bad := range map[string]signed{
		"rollback":        {Revision: 6, Games: []entry{next}},
		"reused revision": {Revision: 7, Games: []entry{next}},
		"missing game":    {Revision: 8, Games: []entry{added}},
		"downgrade":       {Revision: 8, Games: []entry{trainer(old.ID, "1.0.8", []byte("old"))}},
		"changed commit":  {Revision: 8, Games: []entry{substituted}},
		"changed package": {Revision: 8, Games: []entry{trainer(old.ID, old.Version, []byte("new"))}},
	} {
		if err := advance(prev, bad); err == nil {
			t.Errorf("accepted %s", label)
		}
	}
	redirected := old
	redirected.PackageURL = added.PackageURL
	for _, games := range [][]entry{{old, old}, {redirected}, {trainer("../bad", "1.0.0", nil)}} {
		if _, err := trainerFiles(signed{Revision: 8, Games: games}); err == nil {
			t.Error("accepted invalid trainer identity")
		}
	}
}

func TestTrainerCatalogTransportFallback(t *testing.T) {
	m, o, sign := fixture(t)
	m.lan = []string{"http://first.invalid/happycheats/", "http://second.invalid/happycheats/"}
	first, second := m.lan[0]+"cheats.json", m.lan[1]+"cheats.json"
	const name = "HappyCheats-cheat-laundry-1.0.1.zip"
	game := trainer("laundry", "1.0.1", []byte("trainer"))
	raw := sign(signed{Revision: 2, Games: []entry{game}})
	// Missing URLs simulate transport failures at GitHub and the first peer.
	o.files[second], o.files[m.lan[1]+name] = raw, []byte("trainer")
	if err := m.refresh(true, true); err != nil {
		t.Fatal(err)
	}
	got, err := os.ReadFile(m.active["cheats.json"])
	if err != nil || !bytes.Equal(got, raw) || m.active[name] == "" || len(o.requests) < 3 ||
		!slices.Equal(o.requests[:3], []string{catalog, first, second}) {
		t.Fatalf("failed to mirror the signed peer catalog and package: %v, %v", err, o.requests)
	}

	o.files[catalog] = raw
	o.requests = nil
	if err := m.refresh(true, true); err != nil || !slices.Equal(o.requests, []string{catalog}) {
		t.Fatalf("reachable GitHub catalog should suffice: %v, %v", err, o.requests)
	}
	o.requests = nil
	if err := m.refresh(false, true); err == nil || !slices.Equal(o.requests, []string{releases + "latest/download/mirror.json"}) {
		t.Fatalf("client metadata used a trainer fallback: %v", o.requests)
	}
}

func TestTrainerCatalogFallbackFailsClosed(t *testing.T) {
	m, o, sign := fixture(t)
	_, _, otherSigner := fixture(t)
	m.lan = []string{"http://first.invalid/", "http://second.invalid/"}
	first, second := m.lan[0]+"cheats.json", m.lan[1]+"cheats.json"
	game := trainer("sample", "1.0.1", []byte("trainer"))
	o.files[catalog] = sign(signed{Revision: 2, Games: []entry{game}})
	o.files[game.PackageURL] = []byte("trainer")
	if err := m.refresh(true, true); err != nil {
		t.Fatal(err)
	}
	previous := m.active["cheats.json"]
	next := signed{Revision: 3, Games: []entry{game}}
	o.files[first], o.files[second] = sign(next), sign(next)
	reject := func(want ...string) {
		t.Helper()
		o.requests = nil
		if err := m.refresh(true, true); err == nil || m.active["cheats.json"] != previous || !slices.Equal(o.requests, want) {
			t.Fatalf("accepted invalid metadata or continued to another source: %v, %v", err, o.requests)
		}
	}
	o.files[catalog] = otherSigner(next)
	reject(catalog)
	o.files[catalog] = []byte("{}")
	reject(catalog)
	delete(o.files, catalog)
	o.files[first] = otherSigner(next)
	reject(catalog, first)
	o.files[first] = sign(signed{Revision: 3, Games: []entry{trainer("sample", "1.0.0", []byte("trainer"))}})
	reject(catalog, first)
}

func TestTrainerRefreshPreservesVerifiedState(t *testing.T) {
	m, o, sign := fixture(t)
	first := trainer("sample", "1.0.0", []byte("first"))
	next := trainer("sample", "1.0.1", []byte("later"))
	o.files[catalog] = sign(signed{Revision: 1, Games: []entry{first}})
	o.files[first.PackageURL] = []byte("first")
	if err := m.refresh(true, true); err != nil {
		t.Fatal(err)
	}
	previous := m.active["cheats.json"]
	m.lan = []string{"http://mirror.invalid/"}
	name := "HappyCheats-cheat-sample-1.0.1.zip"
	o.files[catalog] = sign(signed{Revision: 2, Games: []entry{next}})
	o.files[m.lan[0]+name] = []byte("wrong")
	o.files[next.PackageURL] = []byte("later")
	o.requests = nil
	if err := m.refresh(true, true); err == nil {
		t.Fatal("accepted corrupt LAN download")
	}
	if len(o.requests) != 2 || o.requests[1] != m.lan[0]+name {
		t.Fatalf("unexpected fallback: %v", o.requests)
	}
	if m.active["cheats.json"] != previous || m.active[name] != "" {
		t.Fatal("published an incomplete catalog")
	}
	m.active = map[string]string{}
	if err := m.refresh(true, false); err != nil || m.active["cheats.json"] != previous {
		t.Fatalf("failed recovery: %v", err)
	}
	delete(o.files, m.lan[0]+name) // Transport errors permit fallback to the signed package.
	if err := m.refresh(true, true); err != nil || m.active[name] == "" {
		t.Fatalf("failed upgrade: %v", err)
	}
	// A restart with a missing archive must fetch that archive even if the
	// signed revision has not changed. A corrupt archive must fail closed.
	if err := os.Remove(m.active[name]); err != nil {
		t.Fatal(err)
	}
	m.active = map[string]string{}
	if err := m.refresh(true, false); !os.IsNotExist(err) || len(m.active) != 0 {
		t.Fatal("activated an incomplete cache on startup")
	}
	if err := m.refresh(true, true); err != nil || m.active[name] == "" {
		t.Fatalf("missing asset was not recovered from unchanged signed metadata: %v", err)
	}
	if err := os.WriteFile(m.active[name], []byte("wrong"), 0600); err != nil {
		t.Fatal(err)
	}
	m.active = map[string]string{}
	if err := m.refresh(true, false); err == nil || len(m.active) != 0 {
		t.Fatal("activated corrupt cache on startup")
	}
	o.requests = nil
	if err := m.refresh(true, true); err == nil || len(m.active) != 0 || len(o.requests) != 1 {
		t.Fatal("ignored or silently replaced a corrupt cached package")
	}
}

func TestClientProofAndSource(t *testing.T) {
	m, o, sign := fixture(t)
	const version = "1.2.3"
	const prefix = releases + "download/v" + version + "/"
	const name = "HappyCheats-" + version + "-win-x64.zip"
	const url = releases + "latest/download/mirror.json"
	sha := strings.Repeat("c", 40)
	var data bytes.Buffer
	archive := zip.NewWriter(&data)
	w, err := archive.Create("HappyCheats/release-source.json")
	if err != nil {
		t.Fatal(err)
	}
	if err = json.NewEncoder(w).Encode(map[string]string{"version": version, "commit": sha}); err != nil {
		t.Fatal(err)
	}
	if err = archive.Close(); err != nil {
		t.Fatal(err)
	}
	pkg := describe(name, data.Bytes())
	feed := signed{Version: version, PackageURL: prefix + name, PackageSize: pkg.Size, Sha256: pkg.Sha256}
	raw := sign(feed)
	exe := []byte("fixture exe")
	proof := signed{Version: version, Repository: repo, Commit: sha, Assets: []asset{
		describe("latest.json", raw), pkg, describe("HappyCheats.exe", exe), describe("HappyCheats-"+version+".exe", exe)}}
	o.files[url], o.files[prefix+"latest.json"], o.files[prefix+name], o.files[prefix+"HappyCheats.exe"] = sign(proof), raw, data.Bytes(), exe
	if err := m.refresh(false, true); err != nil {
		t.Fatal(err)
	}
	saved := m.active["latest.json"]
	for _, v := range []string{version, "1.2.2"} {
		bad := proof
		bad.Version, bad.Commit = v, strings.Repeat("d", 40)
		o.files[url] = sign(bad)
		o.requests = nil
		if err := m.refresh(false, true); err == nil || m.active["latest.json"] != saved || len(o.requests) != 1 {
			t.Fatalf("accepted client substitution or rollback: %s", v)
		}
		if err := validSource(m.active[name], bad); err == nil {
			t.Fatal("accepted mismatched client source")
		}
	}
	bad := feed
	bad.Sha256 = strings.Repeat("0", 64)
	if _, err := clientFiles(proof, bad, raw); err == nil {
		t.Fatal("accepted mismatched package")
	}
	if _, err := clientFiles(proof, feed, sign(bad)); err == nil {
		t.Fatal("accepted mismatched feed bytes")
	}
	m.active = map[string]string{}
	if err := m.refresh(false, false); err != nil || m.active["latest.json"] != saved {
		t.Fatalf("failed client recovery: %v", err)
	}
}

func TestReadOnlyLAN(t *testing.T) {
	m := &mirror{root: t.TempDir(), active: map[string]string{}}
	const lan = "192.168.2.19:1234"
	const pkg = "/happycheats/test.zip"
	request := func(method, path, addr, region string, code int) *httptest.ResponseRecorder {
		t.Helper()
		r := httptest.NewRequest(method, path, nil)
		r.RemoteAddr = addr
		if region != "" {
			r.Header.Set("Range", region)
		}
		w := httptest.NewRecorder()
		m.ServeHTTP(w, r)
		if w.Code != code {
			t.Fatalf("%s %s from %s: status %d, expected %d", method, path, addr, w.Code, code)
		}
		return w
	}
	request("GET", "/health", lan, "", 503)
	p := filepath.Join(m.root, "cache")
	if err := os.WriteFile(p, []byte("abcdef"), 0600); err != nil {
		t.Fatal(err)
	}
	for _, name := range []string{"latest.json", "cheats.json", "test.zip"} {
		m.active[name] = p
	}
	request("GET", "/health", "127.0.0.1:9000", "", 200)
	get := request("GET", pkg, lan, "", 200)
	if get.Body.String() != "abcdef" || !strings.Contains(get.Header().Get("Cache-Control"), "immutable") {
		t.Fatal("incorrect package body or caching")
	}
	head := request("HEAD", pkg, lan, "", 200)
	if head.Body.Len() != 0 || head.Header().Get("Content-Length") != "6" {
		t.Fatal("incorrect HEAD response")
	}
	partial := request("GET", pkg, lan, "bytes=2-4", 206)
	if partial.Body.String() != "cde" || partial.Header().Get("Content-Range") != "bytes 2-4/6" {
		t.Fatal("incorrect byte range")
	}
	request("GET", pkg, lan, "bytes=9-", 416)
	feed := request("GET", "/happycheats/cheats.json", lan, "", 200)
	if feed.Header().Get("Content-Type") != "application/json" || !strings.Contains(feed.Header().Get("Cache-Control"), "no-cache") {
		t.Fatal("incorrect feed headers")
	}
	for _, method := range []string{"POST", "PUT", "PATCH", "DELETE"} {
		request(method, pkg, lan, "", 405)
	}
	for _, path := range []string{"/happycheats/", "/happycheats/cache", "/happycheats/../cache", "/test.zip"} {
		request("GET", path, lan, "", 404)
	}
	for _, addr := range []string{"192.168.20.19:1234", "10.0.0.1:1234", "203.0.113.6:1234", "[2001:db8::1]:1234", "bad"} {
		request("GET", pkg, addr, "", 403)
	}
}
