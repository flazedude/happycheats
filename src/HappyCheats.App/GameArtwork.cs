using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using HappyCheats.Core;
using HappyCheats.Core.Cheats;

namespace HappyCheats.App;

/// <summary>Resolve each image independently, preferring the active trainer over its bundled copy.</summary>
public static class GameArtwork
{
    private static readonly Lazy<BitmapSource> Branding = new(() => BitmapFrame.Create(
        new Uri("pack://application:,,,/HappyCheats;component/Assets/Branding/HappyCheats.png"),
        BitmapCreateOptions.None, BitmapCacheOption.OnLoad));

    public static BitmapSource Icon(IGameModule module, string dataRoot) => Load(module, dataRoot, "icon");
    public static BitmapSource Logo(IGameModule module, string dataRoot) => Load(module, dataRoot, "logo");

    private static BitmapSource Load(IGameModule module, string dataRoot, string kind) =>
        Decode(() => CheatStore.OpenArtwork(module, kind))
        ?? Decode(() => OpenBundled(dataRoot, module.Definition.Id, kind))
        ?? Branding.Value;

    private static Stream? OpenBundled(string dataRoot, string id, string kind)
    {
        if (id.Length is 0 or > 80 || id.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-')) return null;
        var path = ModuleIO.SafePath(dataRoot, $"modules/{id}/artwork/{kind}.png");
        return File.Exists(path) ? File.OpenRead(path) : null;
    }

    private static BitmapSource? Decode(Func<Stream?> open)
    {
        try
        {
            using var stream = open();
            if (stream == null || !CheatStore.HasValidArtworkHeader(stream)) return null;
            // Cache only on the GameItem, so replacing a trainer immediately replaces its images.
            var frame = new PngBitmapDecoder(stream, BitmapCreateOptions.IgnoreImageCache, BitmapCacheOption.OnLoad).Frames[0];
            frame.Freeze();
            return frame;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException
            or NotSupportedException or ArgumentException or InvalidOperationException or COMException)
        {
            // Optional artwork must not prevent a verified trainer from opening.
            return null;
        }
    }
}
