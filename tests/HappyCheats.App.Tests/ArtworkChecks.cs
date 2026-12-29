using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HappyCheats.App;

namespace HappyCheats.App.Tests;

internal static class ArtworkChecks
{
    internal static BitmapSource Branding => BitmapFrame.Create(
        new Uri("pack://application:,,,/HappyCheats;component/Assets/Branding/HappyCheats.png"),
        BitmapCreateOptions.None, BitmapCacheOption.OnLoad);

    internal static bool Matches(BitmapSource actual, BitmapSource expected) =>
        actual.PixelWidth == expected.PixelWidth && actual.PixelHeight == expected.PixelHeight &&
        Pixels(actual).AsSpan().SequenceEqual(Pixels(expected));

    private static byte[] Pixels(BitmapSource bitmap)
    {
        var normalized = new FormatConvertedBitmap(bitmap, PixelFormats.Pbgra32, null, 0);
        var stride = normalized.PixelWidth * 4;
        var pixels = new byte[stride * normalized.PixelHeight];
        normalized.CopyPixels(pixels, stride, 0);
        return pixels;
    }

    internal static void CheckBundled(MainWindow main, string root, Action<bool, string> check)
    {
        using var resources = new System.Resources.ResourceReader(
            typeof(GameArtwork).Assembly.GetManifestResourceStream("HappyCheats.g.resources")!);
        foreach (System.Collections.DictionaryEntry item in resources)
            check(!((string)item.Key).StartsWith("assets/games/", StringComparison.OrdinalIgnoreCase),
                $"Game artwork {item.Key} must ship with its trainer.");
        var branding = Branding;
        foreach (var game in main.Games)
        foreach (var (kind, image) in new[] { ("icon", game.Icon), ("logo", game.Logo) })
        {
            var path = Path.Combine(root, "modules", game.Id, "artwork", kind + ".png");
            if (!File.Exists(path))
            {
                check(Matches(image, branding), $"{game.Id} did not fall back to the app brand for its missing {kind}.");
                continue;
            }
            using var file = File.OpenRead(path);
            var expected = BitmapFrame.Create(file, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            check(image.IsFrozen && Matches(image, expected), $"{game.Id} {kind} differs from its bundled PNG.");
            check(expected.PixelWidth >= 32 && expected.PixelHeight >= 32 && Pixels(expected).Any(b => b != 0) &&
                !Matches(expected, branding), $"{game.Id} {kind} is too small, transparent, or a copy of the app brand.");
        }
    }
}
