using System.Net;
using System.Text.Json;
using HappyCheats.Core.Cheats;
using HappyCheats.Core.Updates;
using HappyCheats.TestSupport;

namespace HappyCheats.Tests;

internal static class ConcurrentFeedTests
{
    public static int RunAll()
    {
        try
        {
            using var fixture = new CheatFixture();
            const string nas = "http://192.168.2.51:17845/happycheats/";
            const string jack = "http://192.168.2.76:17845/happycheats/";
            const string gpd = "http://192.168.2.59:17845/happycheats/";
            const string github = "https://github.com/flazedude/happycheats/releases/latest/download/latest.json";
            var config = new UpdateConfiguration { FeedUrl = jack + "latest.json", FallbackFeedUrl = github,
                FeedUrls = [jack + "latest.json", gpd + "latest.json", github],
                PublicKeyPem = fixture.Configuration.PublicKeyPem };
            foreach (var file in new[] { "update-settings.json", "update-defaults.json" })
                File.WriteAllBytes(Path.Combine(fixture.Root, file), JsonSerializer.SerializeToUtf8Bytes(config, ReleaseSigning.JsonOptions));
            var official = UpdateConfiguration.Load(fixture.Root)!;
            var cheats = CheatFeedConfiguration.FromClient(official)!;
            var sources = official.RuntimeFeeds()!;
            Check(sources.SequenceEqual([nas + "latest.json", jack + "latest.json", gpd + "latest.json", github]),
                "Expected JACK-NAS first in runtime client feeds.");
            Check(cheats.FeedUrls.SequenceEqual([nas + "cheats.json", jack + "cheats.json", gpd + "cheats.json", CheatFeedConfiguration.GitHubFeed]),
                "Expected JACK-NAS first in runtime trainer feeds.");

            const string zip = "HappyCheats-1.2.3-win-x64.zip";
            const string package = "https://github.com/flazedude/happycheats/releases/download/v1.2.3/" + zip;
            var archive = UpdateTests.Package();
            var manifest = UpdateTests.Manifest(archive);
            byte[] Release(string url) => ReleaseSigning.SerializeEnvelope(ReleaseSigning.Sign(
                manifest with { PackageUrl = url }, fixture.Key.ExportPkcs8PrivateKeyPem()));
            var remote = Release(package);
            var handler = new BlockedFeeds(sources, archive);
            using (var http = new HttpClient(handler))
            {
                var client = new UpdateClient(http, official);
                Check(client.CheckTimeout == TimeSpan.FromSeconds(65), "Concurrent timeouts must not add up.");
                var pending = client.CheckAsync("1.0.0");
                handler.WaitForAll();
                handler.Reply(3, remote);
                handler.Reply(2, Release(gpd + zip));
                handler.Reply(1, Release(jack + zip));
                Check(!pending.IsCompleted, "A faster client mirror bypassed the NAS.");
                handler.Reply(0, remote);
                var selected = pending.GetAwaiter().GetResult()!;
                Check(selected.PackageUrl == package, "The original signed NAS manifest must be preserved.");
                client.DownloadAndStageAsync(selected, Path.Combine(fixture.Root, "staging")).GetAwaiter().GetResult();
                Check(handler.Download == nas + zip, "A faster mirror won the client download tie.");
            }

            handler = new BlockedFeeds(cheats.FeedUrls, fixture.Archive);
            using (var http = new HttpClient(handler))
            {
                var client = new CheatUpdateClient(http, cheats);
                var pending = client.CheckAsync(fixture.Store.Root);
                handler.WaitForAll();
                var newest = fixture.Proof(revision: 2);
                handler.Reply(3, newest);
                handler.Reply(2, newest);
                handler.Reply(1, newest);
                Check(!pending.IsCompleted, "A faster trainer mirror bypassed the NAS.");
                handler.Reply(0, newest);
                var result = pending.GetAwaiter().GetResult();
                Check(result.Catalog.Revision == 2 && result.Sources.Select(x => x.Source).SequenceEqual(cheats.FeedUrls),
                    "Trainer selection or download precedence depended on response order.");
                client.InstallAsync(result, fixture.Release, fixture.Store, "0.3.76").GetAwaiter().GetResult();
                Check(handler.Download == nas + fixture.Release.FileName, "A faster mirror won the trainer download tie.");
            }

            void CheckAbort(string[] feeds, Func<HttpClient, CancellationToken, Task> check)
            {
                foreach (var cancel in new[] { true, false })
                {
                    using var stop = new CancellationTokenSource();
                    var blocked = new BlockedFeeds(feeds);
                    using var http = new HttpClient(blocked);
                    var pending = check(http, stop.Token);
                    blocked.WaitForAll();
                    if (cancel) stop.Cancel();
                    else blocked.Reply(1, "{}"u8.ToArray());
                    try { pending.WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult(); }
                    catch (OperationCanceledException) when (cancel && blocked.Cancelled == feeds.Length) { continue; }
                    catch (InvalidDataException) when (!cancel && blocked.Cancelled == feeds.Length - 1) { continue; }
                    throw new Exception("Cancellation or an invalid signature did not stop the pending feed check.");
                }
            }
            CheckAbort(sources, (http, ct) => new UpdateClient(http, official).CheckAsync("1.0.0", ct));
            var emptyStore = Path.Combine(fixture.Root, "aborted");
            CheckAbort(cheats.FeedUrls, (http, ct) => new CheatUpdateClient(http, cheats).CheckAsync(emptyStore, ct));
            Check(!File.Exists(Path.Combine(emptyStore, "catalog.json")), "Aborted check published an unverified catalog.");
            Console.WriteLine("PASS concurrent official feed checks, configured precedence, cancellation and integrity stop.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    // No reply can complete until every request has reached this synthetic handler.
    private sealed class BlockedFeeds(string[] sources, byte[]? package = null) : HttpMessageHandler
    {
        private readonly TaskCompletionSource<byte[]>[] replies = sources.Select(_ => new TaskCompletionSource<byte[]>()).ToArray();
        private readonly CountdownEvent started = new(sources.Length);
        private int cancelled;
        public string? Download { get; private set; }
        public int Cancelled => Volatile.Read(ref cancelled);
        public void WaitForAll() => Check(started.Wait(TimeSpan.FromSeconds(2)), "Feed requests did not overlap.");
        public void Reply(int index, byte[] bytes) => replies[index].SetResult(bytes);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var url = request.RequestUri!.AbsoluteUri;
            if (package != null && url.EndsWith(".zip"))
            {
                Check(Download == null, "Unexpected second package request.");
                Download = url;
                return new(HttpStatusCode.OK) { RequestMessage = request, Content = new ByteArrayContent(package) };
            }
            var index = Array.IndexOf(sources, url);
            Check(index >= 0, "Unexpected source.");
            started.Signal();
            try
            {
                var bytes = await replies[index].Task.WaitAsync(token).ConfigureAwait(false);
                return new(HttpStatusCode.OK) { RequestMessage = request, Content = new ByteArrayContent(bytes) };
            }
            catch (OperationCanceledException) { Interlocked.Increment(ref cancelled); throw; }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) started.Dispose();
            base.Dispose(disposing);
        }
    }
}
