using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using HappyCheats.Core.Cheats;
using HappyCheats.Core.Updates;
using HappyCheats.TestSupport;

namespace HappyCheats.Tests;

internal static class NasMirrorTests
{
    private const string Jack = "http://192.168.2.76:17845/happycheats/";
    private const string Gpd = "http://192.168.2.59:17845/happycheats/";
    private const string Nas = "http://192.168.2.51:17845/happycheats/";
    private const string Git = "https://github.com/flazedude/happycheats/releases/";
    private const string Feed = Git + "latest/download/latest.json";
    private const string Zip = "HappyCheats-1.2.3-win-x64.zip";
    private const string GitZip = Git + "download/v1.2.3/" + Zip;

    public static int RunAll()
    {
        try { CheckAsync().GetAwaiter().GetResult(); Console.WriteLine("PASS NAS client and trainer mirror checks"); return 0; }
        catch (Exception e) { Console.WriteLine("FAIL NAS mirror: " + e); return 1; }
    }

    private static async Task CheckAsync()
    {
        using var f = new CheatFixture();
        var config = new UpdateConfiguration { PublicKeyPem = f.Key.ExportSubjectPublicKeyInfoPem(), FeedUrl = Jack + "latest.json",
            FeedUrls = [Jack + "latest.json", Gpd + "latest.json", Feed], FallbackFeedUrl = Feed };
        void Save(string name, UpdateConfiguration value) =>
            File.WriteAllBytes(Path.Combine(f.Root, name), JsonSerializer.SerializeToUtf8Bytes(value, ReleaseSigning.JsonOptions));
        Save("update-settings.json", config);
        Check(!UpdateConfiguration.Load(f.Root)!.UseNas, "missing defaults");
        using (var wrong = RSA.Create(2048))
        {
            Save("update-defaults.json", config with { PublicKeyPem = wrong.ExportSubjectPublicKeyInfoPem() });
            Check(!UpdateConfiguration.Load(f.Root)!.UseNas, "different signing key");
        }
        Save("update-defaults.json", config);
        Save("update-settings.json", config with { FeedUrls = null, FeedUrl = "https://example.org/custom" });
        var custom = UpdateConfiguration.Load(f.Root)!;
        Check(!custom.UseNas && CheatFeedConfiguration.FromClient(custom) == null, "custom chain");
        Save("update-settings.json", config);
        var trusted = UpdateConfiguration.Load(f.Root)!;
        Check(trusted.FeedUrls!.SequenceEqual(config.FeedUrls) &&
            trusted.RuntimeFeeds()!.SequenceEqual([Jack + "latest.json", Gpd + "latest.json", Nas + "latest.json", Feed]), "official order");
        var trainers = CheatFeedConfiguration.FromClient(trusted)!;
        Check(trainers.FeedUrls.SequenceEqual([Jack + "cheats.json", Gpd + "cheats.json", Nas + "cheats.json", CheatFeedConfiguration.GitHubFeed]), "trainer order");

        var package = UpdateTests.Package();
        var release = UpdateTests.Manifest(package) with { PackageUrl = GitZip };
        byte[] Sign(ReleaseManifest value) => ReleaseSigning.SerializeEnvelope(ReleaseSigning.Sign(value, f.Key.ExportPkcs8PrivateKeyPem()));
        var signed = Sign(release);
        var old = Sign(release with { Version = "1.2.2", PackageUrl = GitZip.Replace("1.2.3", "1.2.2") });
        var invalid = ReleaseSigning.SerializeEnvelope(ReleaseSigning.Sign(release, f.Key.ExportPkcs8PrivateKeyPem()) with { Signature = "AAAA" });
        var pc = Sign(release with { PackageUrl = Jack + Zip });
        foreach (var mode in new[] { "nas", "online-pc", "offline-nas", "stale", "retry", "bad-zip", "bad-feed", "wrong-url" })
        {
            var downloads = new ConcurrentQueue<string>();
            using var http = new HttpClient(new Handler(url =>
            {
                if (url.EndsWith(".zip"))
                {
                    downloads.Enqueue(url);
                    if (url == Nas + Zip && mode == "retry") throw new HttpRequestException("disconnected");
                    return mode == "bad-zip" ? new byte[package.Length] : package;
                }
                if (url == Feed) return signed;
                if (url == Jack + "latest.json" && mode == "online-pc") return pc;
                if (url != Nas + "latest.json" || mode == "offline-nas") throw new HttpRequestException("offline");
                return mode switch { "stale" => old, "bad-feed" => invalid, "wrong-url" => pc, _ => signed };
            }));
            var client = new UpdateClient(http, trusted);
            if (mode is "bad-feed" or "wrong-url")
            {
                await Reject(() => client.CheckAsync("1.0.0"));
                Check(downloads.IsEmpty, mode);
                continue;
            }
            var selected = (await client.CheckAsync("1.0.0"))!;
            Check(selected.PackageUrl == (mode == "online-pc" ? Jack + Zip : GitZip), "preserve signed URL");
            Task<StagedUpdate> Download() => client.DownloadAndStageAsync(selected, Path.Combine(f.Root, "staged"));
            if (mode == "bad-zip") await Reject(Download);
            else Check(File.Exists(Path.Combine((await Download()).PackageDirectory, "HappyCheats.exe")), "extracted client");
            string[] expected = mode switch { "online-pc" => [Jack + Zip], "stale" or "offline-nas" => [GitZip],
                "retry" => [Nas + Zip, GitZip], _ => [Nas + Zip] };
            Check(downloads.SequenceEqual(expected), mode);
        }

        // Re-resolve the NAS between the signed catalog and package. Never adopt a PC's reserved IP.
        var proof = f.Proof();
        var requestLog = new ConcurrentQueue<string>();
        var address = "192.168.2.92";
        var lan = new Handler(url =>
        {
            requestLog.Enqueue(url);
            if (!url.StartsWith(Nas.Replace("192.168.2.51", address), StringComparison.Ordinal)) throw new HttpRequestException("PC offline");
            return url.EndsWith(".zip") ? f.Archive : proof;
        });
        using var direct = new HttpClient(new LanUpdateHandler(new Handler(url =>
        {
            Check(url == CheatFeedConfiguration.GitHubFeed, "trainer should download via NAS");
            return proof;
        }), lan, (name, _) => Task.FromResult<IPAddress[]>(name == "JACK-NAS.local"
            ? [IPAddress.Parse("192.168.2.59"), IPAddress.Parse("192.168.2.76"), IPAddress.Parse(address)]
            : [IPAddress.Parse("192.168.2.51")]), TimeSpan.FromSeconds(1)));
        var trainer = new CheatUpdateClient(direct, trainers);
        var result = await trainer.CheckAsync(f.Store.Root);
        Check(result.Sources.Select(x => x.Source).SequenceEqual([Nas + "cheats.json", CheatFeedConfiguration.GitHubFeed]), "trainer proofs");
        address = "192.168.2.93";
        await trainer.InstallAsync(result, f.Release, f.Store, "0.3.76");
        Check(requestLog.Count == 4 && requestLog.Last() == Nas.Replace(".51:", ".93:") + f.Release.FileName, "trainer DHCP change");
    }

    private static async Task Reject(Func<Task> action)
    {
        try { await action(); } catch (InvalidDataException) { return; }
        throw new Exception("Expected an integrity failure.");
    }

    private static void Check(bool condition, string name)
    { if (!condition) throw new Exception("NAS check failed: " + name); }

    private sealed class Handler(Func<string, byte[]> fetch) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                { RequestMessage = request, Content = new ByteArrayContent(fetch(request.RequestUri!.AbsoluteUri)) });
    }
}
