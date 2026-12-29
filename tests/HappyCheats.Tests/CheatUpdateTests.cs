using System.Net;
using HappyCheats.Core;
using HappyCheats.Core.Cheats;
using HappyCheats.Core.Updates;
using HappyCheats.TestSupport;

namespace HappyCheats.Tests;
internal static class CheatUpdateTests
{
    public static int RunAll()
    {
        var failures = 0; var passed = 0;
        void Run(string name, Func<Task> test)
        {
            try { test().GetAwaiter().GetResult(); passed++; Console.WriteLine("PASS cheat updates: " + name); }
            catch (Exception error) { failures++; Console.WriteLine("FAIL cheat updates: " + name + " · " + error); }
        }
        Run("new game loads outside built-in catalog and dispatches shared interfaces", async () =>
        {
            using var f = new CheatFixture(); Assert(!ModuleCatalog.Create().Any(x => x.Definition.Id == "future-game"));
            await f.Install(); var module = f.Store.Load([], new Dictionary<string, string>(), "0.3.65", e => throw new Exception(e)).Single();
            Assert(module.GameExecutables.Single() == "FutureGame.exe" && module.Definition.Features.Count == 3);
            var installation = await module.DiscoverAsync(); var status = await module.ReadStatusAsync(installation);
            await module.SendAsync(installation, status, "future_health", true);
            await ((IFeatureValueModule)module).SetValueAsync(installation, status, "future_amount", 42);
            await ((IFeatureChoiceModule)module).SelectAsync(installation, status, "future_speed", "2");
            var after = await module.ReadStatusAsync(installation);
            Assert(after.Enabled["future_health"] && after.Values["future_amount"] == "42" && after.Values["speed"] == "2");
            Assert(System.Runtime.Loader.AssemblyLoadContext.GetLoadContext(module.GetType().Assembly) != System.Runtime.Loader.AssemblyLoadContext.Default);
        });
        Run("newer bundled game supersedes older downloaded version", async () =>
        {
            using var f = new CheatFixture(); await f.Install();
            Assert(f.Store.Load([], new Dictionary<string,string> { ["future-game"] = "2.0.0" }, "0.3.65", _ => { }).Count == 0);
            Assert(f.Store.InstalledVersions(new Dictionary<string,string> { ["future-game"] = "2.0.0" })["future-game"] == "2.0.0");
        });
        Run("artwork header limits apply before decoding or publishing", () =>
        {
            var header = new byte[33];
            new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, 73, 72, 68, 82 }.CopyTo(header, 0);
            using var stream = new MemoryStream(header);
            Assert(!CheatStore.HasValidArtworkHeader(stream));
            header[18] = header[22] = 16; // 4096 × 4096
            Assert(CheatStore.HasValidArtworkHeader(stream) && stream.Position == 0);
            header[23] = 1;
            Assert(!CheatStore.HasValidArtworkHeader(stream));
            header[23] = 0;
            header[19] = 1;
            Assert(!CheatStore.HasValidArtworkHeader(stream));
            header[19] = header[0] = 0;
            Assert(!CheatStore.HasValidArtworkHeader(stream));
            return Task.CompletedTask;
        });
        Run("optional artwork stays private to each loaded trainer version", async () =>
        {
            using var f = new CheatFixture(icon: [1, 2, 3], logo: [4, 5]);
            await f.Install();
            var old = f.Store.Load([], new Dictionary<string, string>(), "0.3.65", e => throw new Exception(e)).Single();
            try
            {
                using var icon = CheatStore.OpenArtwork(old, "icon")!;
                Assert(icon.CanRead && !icon.CanWrite && icon.ReadByte() == 1);
                Assert(icon is not MemoryStream memory || !memory.TryGetBuffer(out _));
                using var another = CheatStore.OpenArtwork(old, "icon")!;
                Assert(another.ReadByte() == 1 && icon.ReadByte() == 2);
                Assert(CheatStore.OpenArtwork(old, "../lib/HappyCheats.Core.dll") == null);
                Assert(CheatStore.OpenArtwork(ModuleCatalog.Create().First(), "icon") == null);
                f.PreparePackage("1.0.1", [6], null);
                await f.Install();
                var updated = f.Store.LoadInstalled(f.Release, "0.3.65");
                var unloading = false;
                System.Runtime.Loader.AssemblyLoadContext.GetLoadContext(updated.GetType().Assembly)!.Unloading += _ => unloading = true;
                try
                {
                    using var newer = CheatStore.OpenArtwork(updated, "icon")!;
                    Assert(newer.ReadByte() == 6 && CheatStore.OpenArtwork(updated, "logo") == null);
                }
                finally { CheatStore.ReleaseModule(updated); }
                using var logo = CheatStore.OpenArtwork(old, "logo")!;
                Assert(unloading && logo.ReadByte() == 4 && icon.ReadByte() == 3);
            }
            finally { CheatStore.ReleaseModule(old); }
        });
        Run("artwork ignores unsigned additions and retains verified bytes after disk tampering", async () =>
        {
            using var f = new CheatFixture(icon: [10, 20]);
            await f.Install();
            var module = f.Store.LoadInstalled(f.Release, "0.3.65");
            try
            {
                var icon = Directory.GetFiles(f.Store.Root, "icon.png", SearchOption.AllDirectories).Single();
                File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(icon)!, "logo.png"), [99]);
                Assert(CheatStore.OpenArtwork(module, "logo") == null);
                File.WriteAllBytes(icon, [11, 21]);
                using var image = CheatStore.OpenArtwork(module, "icon")!;
                Assert(image.ReadByte() == 10 && image.ReadByte() == 20 && image.ReadByte() == -1);
                var errors = new List<string>();
                var blocked = f.Store.Load([], new Dictionary<string, string>(), "0.3.65", errors.Add).Single();
                Assert(errors.Count == 1 && CheatStore.OpenArtwork(blocked, "icon") == null);
                File.WriteAllBytes(icon, [10, 20]);
                var archive = Directory.GetFiles(f.Store.Root, "package.zip", SearchOption.AllDirectories).Single();
                var changed = File.ReadAllBytes(archive);
                changed[^1] ^= 1;
                File.WriteAllBytes(archive, changed);
                using var retained = CheatStore.OpenArtwork(module, "icon")!;
                Assert(retained.ReadByte() == 10);
                await Fails(() => Task.FromResult(f.Store.LoadInstalled(f.Release, "0.3.65")));
            }
            finally { CheatStore.ReleaseModule(module); }
        });
        Run("8 MiB artwork limit applies independently without rejecting older packages", async () =>
        {
            const int limit = 8 * 1024 * 1024;
            Assert(CheatStore.MaximumArtworkBytes == limit);
            using var f = new CheatFixture(icon: new byte[limit + 1], logo: new byte[limit]);
            await f.Install();
            var module = f.Store.LoadInstalled(f.Release, "0.3.65");
            try
            {
                using var logo = CheatStore.OpenArtwork(module, "logo");
                Assert(logo?.Length == limit && CheatStore.OpenArtwork(module, "icon") == null);
            }
            finally { CheatStore.ReleaseModule(module); }
        });
        Run("tampered feed and wrong channel cannot activate", async () =>
        {
            using var f = new CheatFixture(); var bad = f.Proof(); bad[bad.Length / 2] ^= 1;
            await Fails(() => f.Install(proof: bad));
            await Fails(() => Task.Run(() => CheatSigning.Verify(f.Proof(), f.Configuration.PublicKeyPem, "beta")));
            Assert(!File.Exists(Path.Combine(f.Store.Root,"active","future-game.json")));
        });
        Run("unsupported client/API cannot mutate active receipt", async () =>
        {
            using var f = new CheatFixture(); await Fails(() => f.Install(f.Release with { MinimumClientVersion = "9.0.0" }));
            await Fails(() => f.Install(f.Release with { ContractVersion = 2 }));
            Assert(!Directory.Exists(Path.Combine(f.Store.Root, "active")));
        });
        Run("cancellation and bad archive preserve active package", async () =>
        {
            using var f = new CheatFixture(); await f.Install(); var path=Path.Combine(f.Store.Root,"active","future-game.json"); var active=File.ReadAllBytes(path);
            using var canceled = new CancellationTokenSource(); canceled.Cancel(); await Fails(() => f.Install(token: canceled.Token));
            var next = f.Release with { Version = "1.0.1", PackageUrl = f.Release.PackageUrl.Replace("1.0.0", "1.0.1"), Sha256 = new('b',64) };
            await Fails(() => f.Install(next)); Assert(File.ReadAllBytes(path).SequenceEqual(active));
        });
        Run("downgrade and same-version substitution rejected", async () =>
        {
            using var f = new CheatFixture(); await f.Install(); await Fails(() => f.Install(f.Release with { Sha256 = new('c',64) }));
            await Fails(() => f.Install(f.Release with { Version = "0.9.0", PackageUrl = f.Release.PackageUrl.Replace("1.0.0", "0.9.0") }));
        });
        Run("corrupt installed payload blocked and explicitly repaired", async () =>
        {
            using var f = new CheatFixture(); await f.Install();
            var payload = Directory.GetFiles(f.Store.Root,"fixture.txt",SearchOption.AllDirectories).Single(); File.WriteAllText(payload,"corrupt");
            var errors = new List<string>(); var blocked = f.Store.Load([],new Dictionary<string,string>(),"0.3.65",errors.Add).Single();
            Assert(errors.Count == 1); await Fails(() => blocked.LaunchAsync(new("", "", false, false, false, false, "")));
            await f.Install(); Assert(f.Store.Load([],new Dictionary<string,string>(),"0.3.65", e => throw new Exception(e)).Single().Definition.Id == "future-game");
            Assert(Directory.Exists(Path.Combine(f.Store.Root,"recovery")));
        });
        Run("concurrent mutation reports busy", async () =>
        {
            using var f = new CheatFixture(); Directory.CreateDirectory(f.Store.Root);
            using var gate = new FileStream(Path.Combine(f.Store.Root,"install.lock"),FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);
            await Fails(() => f.Install()); Assert(!Directory.Exists(Path.Combine(f.Store.Root,"active")));
        });
        Run("stale LAN cannot hide GitHub; only matching package fallback", async () =>
        {
            using var f = new CheatFixture(); var current = f.Proof(revision: 2);
            var stale = CheatSigning.Sign(new() {Revision=1, Games=[]},f.Key.ExportPkcs8PrivateKeyPem());
            using var handler = new Handler(url => url.EndsWith(".zip") ? (url.StartsWith("https:") ? Bytes(f.Archive) : new(HttpStatusCode.ServiceUnavailable)) : Bytes(url.Contains("192.168.2.76") ? stale : current));
            using var http = new HttpClient(handler); var client = new CheatUpdateClient(http,f.Configuration);
            var check = await client.CheckAsync(f.Store.Root); Assert(check.Catalog.Revision==2 && handler.Requests.Count==3);
            await client.InstallAsync(check,f.Release,f.Store,"0.3.65");
            Assert(!handler.Requests.Any(x=> x.Contains("192.168.2.76") && x.EndsWith(".zip")));
            Assert(handler.Requests.Any(x=> x.Contains("192.168.2.59") && x.EndsWith(".zip")) && handler.Requests.Contains(f.Release.PackageUrl));
        });
        Run("discovery routes only the matching trainer archive to the current GPD address", async () =>
        {
            using var f = new CheatFixture();
            var current = f.Proof(revision: 2);
            var stale = CheatSigning.Sign(new() { Revision = 1, Games = [] }, f.Key.ExportPkcs8PrivateKeyPem());
            var internet = new Handler(_ => Bytes(current));
            var lan = new Handler(url => Bytes(url.EndsWith(".zip") ? f.Archive : url.Contains(".85:") ? stale : current));
            using var http = new HttpClient(new LanUpdateHandler(internet, lan, (name, _) =>
                Task.FromResult<IPAddress[]>([IPAddress.Parse(name.StartsWith("JACK-PC", StringComparison.OrdinalIgnoreCase)
                    ? "192.168.2.85" : "192.168.2.88")]), TimeSpan.FromSeconds(1)));
            var client = new CheatUpdateClient(http, f.Configuration);
            var check = await client.CheckAsync(f.Store.Root);
            Assert(check.Sources.Select(s => s.Source).SequenceEqual(f.Configuration.FeedUrls));
            await client.InstallAsync(check, f.Release, f.Store, "0.3.65");
            Assert(internet.Requests.SequenceEqual(new[] { CheatFeedConfiguration.GitHubFeed }));
            Assert(lan.Requests.SequenceEqual(new[] { "http://192.168.2.85:17845/happycheats/cheats.json",
                "http://192.168.2.88:17845/happycheats/cheats.json", "http://192.168.2.88:17845/happycheats/" + f.Release.FileName }));
        });
        Run("integrity failure stops without download fallback", async () =>
        {
            using var f = new CheatFixture(); using var handler = new Handler(url => url.EndsWith(".zip") ? Bytes(new byte[f.Archive.Length]) : Bytes(f.Proof()));
            using var http = new HttpClient(handler); var client = new CheatUpdateClient(http,f.Configuration);
            var check=await client.CheckAsync(f.Store.Root); await Fails(()=>client.InstallAsync(check,f.Release,f.Store,"0.3.65"));
            Assert(handler.Requests.Count(x=>x.EndsWith(".zip"))==1 && !handler.Requests.Contains(f.Release.PackageUrl));
        });
        Run("interrupted or stalled matching LAN transfer can use the next exact source", async () =>
        {
            foreach (var stall in new[] { false, true })
            {
                using var f = new CheatFixture();
                using var handler = new Handler(url => !url.EndsWith(".zip") ? Bytes(f.Proof()) : url.Contains("192.168.2.76")
                    ? new(HttpStatusCode.OK) { Content = new StreamContent(new InterruptedStream(f.Archive, stall)) } : Bytes(f.Archive));
                using var http = new HttpClient(handler); var client = new CheatUpdateClient(http, f.Configuration, TimeSpan.FromMilliseconds(100));
                var check = await client.CheckAsync(f.Store.Root); await client.InstallAsync(check, f.Release, f.Store, "0.3.65");
                Assert(handler.Requests.Count(x => x.EndsWith(".zip")) == 2 && !handler.Requests.Contains(f.Release.PackageUrl));
            }
        });
        Run("conflicting signed feeds rejected", async () =>
        {
            using var f = new CheatFixture(); var conflict=f.Proof(f.Release with { Sha256=new('d',64) },revision:2);
            using var handler=new Handler(url=>Bytes(url.Contains("192.168.2.76")?conflict:f.Proof()));
            using var http=new HttpClient(handler); await Fails(()=>new CheatUpdateClient(http,f.Configuration).CheckAsync(f.Store.Root));
        });
        Run("all bundled modules meet downloadable menu contract", () =>
        {
            foreach (var module in ModuleCatalog.Create()) CheatStore.ValidateModule(module,module.Definition.Id); return Task.CompletedTask;
        });
        Run("progress describes source fallback, verified setup and cache reuse", async () =>
        {
            using var f = new CheatFixture();
            using var handler = new Handler(url => url.Contains("192.168.2.76") ? new(HttpStatusCode.ServiceUnavailable)
                : Bytes(url.EndsWith(".zip") ? f.Archive : f.Proof()));
            using var http = new HttpClient(handler);
            var client = new CheatUpdateClient(http, f.Configuration);
            var activities = new List<CheatUpdateActivity>();
            var bytes = new List<UpdateProgress>();
            client.ActivityChanged += activities.Add;
            var check = await client.CheckAsync(f.Store.Root);
            Assert(activities.Any(x => x.Stage == CheatUpdateStage.SourceUnavailable && x.Source!.Contains("192.168.2.76")));
            Assert(activities.Count(x => x.Stage == CheatUpdateStage.SourceVerified) == 2);
            await client.InstallAsync(check, f.Release, f.Store, "0.3.65", new CaptureProgress(bytes.Add));
            Assert(bytes.First().BytesReceived == 0 && bytes.Last().BytesReceived == f.Release.PackageSize);
            var stages = activities.Select(x => x.Stage).ToList();
            Assert(stages.IndexOf(CheatUpdateStage.Downloading) < stages.IndexOf(CheatUpdateStage.VerifyingPackage));
            Assert(stages.IndexOf(CheatUpdateStage.VerifyingPackage) < stages.IndexOf(CheatUpdateStage.Extracting));
            Assert(stages.IndexOf(CheatUpdateStage.Extracting) < stages.IndexOf(CheatUpdateStage.SavingPackage));
            activities.Clear(); bytes.Clear();
            await client.InstallAsync(check, f.Release, f.Store, "0.3.65", new CaptureProgress(bytes.Add));
            Assert(activities.Any(x => x.Stage == CheatUpdateStage.ReusingCache) && bytes.Count == 0);
        });
        Console.WriteLine($"Independent cheat updates: {passed} passed, {failures} failed."); return failures;
    }
    private static HttpResponseMessage Bytes(byte[] value) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(value) };
    private sealed class CaptureProgress(Action<UpdateProgress> capture) : IProgress<UpdateProgress>
    { public void Report(UpdateProgress value) => capture(value); }
    private static void Assert(bool value) { if (!value) throw new Exception("Assertion failed."); }
    private static async Task Fails(Func<Task> action) { try { await action(); } catch { return; } throw new Exception("Expected failure."); }
    private sealed class Handler(Func<string,HttpResponseMessage> response) : HttpMessageHandler
    {
        public List<string> Requests { get; } = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        { var url=request.RequestUri!.AbsoluteUri; Requests.Add(url); var result=response(url); result.RequestMessage=request; return Task.FromResult(result); }
    }
    private sealed class InterruptedStream(byte[] bytes, bool stall) : MemoryStream(bytes)
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            if (stall) await Task.Delay(Timeout.InfiniteTimeSpan, token);
            throw new IOException("Synthetic disconnected transfer");
        }
    }
}
