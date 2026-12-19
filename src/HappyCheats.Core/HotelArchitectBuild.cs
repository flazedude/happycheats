namespace HappyCheats.Core;

// Use a single exact executable identity to choose both the UE4SS settings
// and the inspected native difficulty target. Never infer it from a version.
internal sealed record HotelArchitectBuild(
    string SteamBuild, uint ImageTimestamp, uint ImageSize, long TargetRva,
    long GetterRva, string GetterBytes, long SetterRva, long GateRva, string GateBytes)
{
    internal static readonly HotelArchitectBuild Current = new(
        HotelArchitectModule.SupportedSteamBuild, 353763162, 179499008, 0x9D06CF1,
        0x4EC3990, "488d055933e404c3", 0x4B8ADB0, 0x4EC5000, "803dea1ce404004c8bf80f8441010000");
    internal static readonly HotelArchitectBuild Previous = new(
        "25340122", 2252431335, 168026112, 0x9323F21,
        0x4A11B00, "488d0519249104c3", 0x4789490, 0x4A13165, "803db50d910400488bf80f8402010000");

    internal static HotelArchitectBuild? ForHash(string? hash) =>
        string.Equals(hash, HotelArchitectModule.SupportedExecutableHash, StringComparison.OrdinalIgnoreCase) ? Current :
        string.Equals(hash, HotelArchitectModule.PreviousExecutableHash, StringComparison.OrdinalIgnoreCase) ? Previous : null;
}
