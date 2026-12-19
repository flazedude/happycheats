using System;

namespace HappyCheats.Core;

// Compiled into the client module, the in-game plugin and the offline inspector.
internal static class BuilderSimulatorBuilds
{
    internal const string Current = "27087116";
    internal const string CurrentHash = "F1D73972BB7BC1EB2AA021604FA46EE23230B02B675870C49B8D374A8E393EB9";
    internal const string PreviousHash = "0786962D80AA8B6BFCE8561FCD1502C982B33F6856E59A5567864BB10DE7279D";

    internal static string Identify(string hash)
    {
        if (string.Equals(hash, CurrentHash, StringComparison.OrdinalIgnoreCase)) return Current;
        if (string.Equals(hash, PreviousHash, StringComparison.OrdinalIgnoreCase)) return "26462579";
        return string.Empty;
    }
}
