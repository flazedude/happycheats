using System.Security.Cryptography;

namespace HappyCheats.Core.EldenRing;

/// <summary>Read-only checks for loaded files in the verified Elden Ring executable directory.</summary>
internal sealed class EldenRingRuntimeFiles : IDisposable
{
    // Steam build 25827938, depot 1245621, manifest 1925130620768035844.
    // Pin reviewed bytes in the signed module, independent of the local Steam cache.
    private static readonly Dictionary<string, (long Length, string Sha256)> SteamFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["amd_ags_x64.dll"] = (107520, "22FCD34A61BFCB85619FF3520623D13A31CF5F05FC1B8EB427D5F80E0B0314B5"),
        ["bink2w64.dll"] = (415440, "67ED6F952D057DD15DEBDB91637CD5F4BAFF30987581310934013AE892ABEA43"),
        ["eossdk-win64-shipping.dll"] = (19521464, "49C2DFCAA1B07248F77885475A67AA7EA745B2E19D8B1E7C6433600A5493668D"),
        ["oo2core_6_win64.dll"] = (1085952, "988E8226D129B03011A96F51B476E86D38C0C3E817266375A78A7CF3B85D93C4"),
        ["steam_api64.dll"] = (265504, "CA1FA9A7609AB10B7926400559CF073E5888423CC156AF72C6027D72A89EEA73")
    };

    // Keep verified files open without write/delete sharing for this session only.
    // Environment checks run on every poll and must not rehash the entire runtime.
    private readonly Dictionary<string, FileStream> verified = new(StringComparer.OrdinalIgnoreCase);

    internal void Check(string name, string path)
    {
        var file = Path.GetFileName(path);
        if (!file.Equals(name, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Elden Ring module name does not match its file. Close the game and verify the Steam installation.");

        // The executable has its own build and image checks. Preserve existing Direct3D support.
        if (name.Equals("eldenring.exe", StringComparison.OrdinalIgnoreCase)
            || name.Equals("D3D12.dll", StringComparison.OrdinalIgnoreCase)
            || name.Equals("D3D12Core.dll", StringComparison.OrdinalIgnoreCase)) return;
        if (!SteamFiles.TryGetValue(name, out var expected))
            throw new IOException($"Unsupported Elden Ring game-folder module: {file}. Close the game and verify its Steam files. / 不支持此游戏目录模块，请关闭游戏并验证 Steam 文件。");
        if (verified.ContainsKey(path)) return;
        try
        {
            var safePath = ModuleIO.SafePath(Path.GetDirectoryName(path)!, file);
            verified.Add(path, OpenVerified(safePath, expected.Length, expected.Sha256));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new IOException($"Could not verify Elden Ring file {file}. Close the game, verify Steam files and check for a trainer update. / 无法验证文件，请关闭游戏、验证 Steam 文件并检查修改器更新。", error);
        }
    }

    internal static FileStream OpenVerified(string path, long length, string sha256)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (stream.Length != length || Convert.ToHexString(SHA256.HashData(stream)) != sha256)
                throw new IOException("Elden Ring runtime file size or SHA-256 mismatch.");
            return stream;
        }
        catch { stream.Dispose(); throw; }
    }

    public void Dispose()
    {
        foreach (var stream in verified.Values) stream.Dispose();
        verified.Clear();
    }
}
