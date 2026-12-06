using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;

namespace Zhibei.Desktop;

sealed class Covers(ContentService network, string directory, CancellationToken lifetime)
    : CoverCache<BitmapImage>(network, directory, lifetime, Decode)
{
    static async Task<BitmapImage> Decode(byte[] bytes, int width, CancellationToken token)
    {
        using var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream))
        {
            writer.WriteBytes(bytes);
            await writer.StoreAsync().AsTask(token);
            writer.DetachStream();
        }
        stream.Seek(0);
        var image = new BitmapImage { DecodePixelWidth = width };
        await image.SetSourceAsync(stream).AsTask(token);
        return image;
    }
}
