using System.IO;
using System.Windows.Media.Imaging;

namespace Zhibei.Desktop;

sealed class Covers(ContentService network, string directory, CancellationToken lifetime)
    : CoverCache<BitmapImage>(network, directory, lifetime, Decode)
{
    static Task<BitmapImage> Decode(byte[] bytes, int width, CancellationToken token) => Task.Run(() =>
    {
        using var data = new MemoryStream(bytes);
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.DecodePixelWidth = width;
        bitmap.StreamSource = data;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }, token);
}
