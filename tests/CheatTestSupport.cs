using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using HappyCheats.Core.Cheats;

namespace HappyCheats.TestSupport;
internal sealed class CheatFixture : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "HappyCheats-cheat-tests-" + Guid.NewGuid().ToString("N"));
    public RSA Key { get; } = RSA.Create(2048);
    public byte[] Archive { get; private set; } = [];
    public CheatRelease Release { get; private set; } = new();
    private long revision;
    public CheatFeedConfiguration Configuration => new(Key.ExportSubjectPublicKeyInfoPem(), "stable", ["http://192.168.2.76:17845/happycheats/cheats.json", "http://192.168.2.59:17845/happycheats/cheats.json", CheatFeedConfiguration.GitHubFeed]);
    public CheatStore Store => new(Path.Combine(Root, "store"), Configuration);
    public CheatFixture(byte[]? icon = null, byte[]? logo = null)
    {
        Directory.CreateDirectory(Root);
        PreparePackage("1.0.0", icon, logo);
    }

    public void PreparePackage(string version, byte[]? icon, byte[]? logo)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, true))
        {
            void Add(string path, ReadOnlySpan<byte> bytes)
            {
                using var stream = zip.CreateEntry(path).Open();
                stream.Write(bytes);
            }
            Add("lib/HappyCheats.Core.dll", File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", "FutureGame.dll")));
            Add("payload/future-game/fixture.txt", "synthetic payload"u8);
            if (icon != null) Add("artwork/icon.png", icon);
            if (logo != null) Add("artwork/logo.png", logo);
        }
        Archive = output.ToArray();
        Release = new() { Id = "future-game", Name = "Future Game", Version = version, ModuleType = "HappyCheats.Core.FutureGameModule", SourceCommit = new('a', 40),
            PackageUrl = $"https://github.com/flazedude/happycheats/releases/download/cheat-future-game-{version}/HappyCheats-cheat-future-game-{version}.zip",
            PackageSize = Archive.Length, Sha256 = Convert.ToHexString(SHA256.HashData(Archive)).ToLowerInvariant() };
        revision++;
    }
    public byte[] Proof(CheatRelease? release = null, long? revision = null) => CheatSigning.Sign(new() { Revision = revision ?? this.revision, Games = [release ?? Release] }, Key.ExportPkcs8PrivateKeyPem());
    public Task Install(CheatRelease? release = null, byte[]? proof = null, CancellationToken token = default) => Store.InstallAsync(release ?? Release, proof ?? Proof(release), path => File.WriteAllBytesAsync(path, Archive, token), "0.3.65", token);
    public void Dispose()
    {
        Key.Dispose();
        var resolved = Path.GetFullPath(Root);
        if (!resolved.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(resolved).StartsWith("HappyCheats-cheat-tests-")) throw new IOException("Unsafe test cleanup path.");
        if (Directory.Exists(resolved)) Directory.Delete(resolved, true);
    }
}
