using System.Security.Cryptography;

namespace LaundryTrainer;

internal sealed record SupportedBuild(string SteamBuild, string NativeSha256, string MetadataSha256);

// Compiled into both the installer and the mod. Each pair identifies one inspected
// build. Never mix the assembly from one build with the metadata from another.
internal sealed class CompatibilityProfile
{
    internal static CompatibilityProfile Current { get; } = new(
        new SupportedBuild("27607359",
            "D9FC3179C99913B23876476E71C9E5A13370B59919E687A5965C99A303BE2A10",
            "200F71FD88253ADBBEE63EEACDF29760281CE1323C66BE53B8C1D35910B475B6"),
        new SupportedBuild("22778860",
            "7CB67E3558EB20B78090BF6A28DE3DCB002EC48970444E40CB6974C83703D7D5",
            "A3B7237C05C00A3D46713B1C022BD8075B79B84A08C649679EDB5B13F9317761"));

    private readonly SupportedBuild[] _builds;

    internal CompatibilityProfile(params SupportedBuild[] builds) => _builds = builds;

    internal string? Identify(string native, string metadata) => _builds.FirstOrDefault(build =>
        build.NativeSha256.Equals(native, StringComparison.OrdinalIgnoreCase) &&
        build.MetadataSha256.Equals(metadata, StringComparison.OrdinalIgnoreCase))?.SteamBuild;

    internal void Verify(string directory)
    {
        var native = Hash(Path.Combine(directory, "GameAssembly.dll"));
        var metadata = Hash(Path.Combine(directory, "Laundry Store Simulator_Data", "il2cpp_data", "Metadata", "global-metadata.dat"));
        if (Identify(native, metadata) is null)
            throw new NotSupportedException($"游戏版本未经验证：GameAssembly.dll SHA256 {native}，global-metadata.dat SHA256 {metadata}。修改功能已停用，请在游戏库中更新修改器。");
    }

    private static string Hash(string path)
    {
        using var input = File.OpenRead(path);
        using var algorithm = SHA256.Create();
        return Convert.ToHexString(algorithm.ComputeHash(input));
    }
}
