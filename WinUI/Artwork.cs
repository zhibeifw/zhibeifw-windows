using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Zhibei.Desktop;

internal sealed partial class MainWindow
{
    Border Artwork(Course course, int width)
    {
        var frame = new Border
        {
            Height = width * 9.0 / 16.0, Width = width, CornerRadius = new CornerRadius(Number("radius", "thumbnail")),
            Background = Color("backgroundSecondary"), HorizontalAlignment = HorizontalAlignment.Left,
        };
        var image = new Image { Stretch = Stretch.UniformToFill };
        AutomationProperties.SetAccessibilityView(image, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        frame.Child = image;
        if (!Catalog.ValidPath(course.Cover))
        {
            ShowFallback();
            return frame;
        }

        bool visible = false;
        bool loading = false;
        bool retryWhenOnline = false;
        frame.Loaded += (_, _) => artworkConnection.Reconnected += RetryAfterReconnect;
        frame.Unloaded += (_, _) =>
        {
            artworkConnection.Reconnected -= RetryAfterReconnect;
            visible = false;
        };
        frame.EffectiveViewportChanged += async (_, e) =>
        {
            var area = e.EffectiveViewport;
            bool wasVisible = visible;
            visible = area.Width > 0 && area.Height > 0 && area.Right > 0 && area.Bottom > 0 &&
                area.Left < frame.Width && area.Top < frame.Height;
            if (!visible || wasVisible || loading || image.Source is not null || closed) return;
            if (retryWhenOnline) RetryAfterReconnect();
            else await LoadArtwork(afterReconnect: false);
        };
        return frame;

        void ShowFallback()
        {
            if (new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast) return;
            var palette = Design.GetProperty("contentPalette").GetProperty("colors");
            frame.Background = Hex(palette[(int)(CategoryHash(course.Id) % (uint)palette.GetArrayLength())].GetString()!);
        }

        void RetryAfterReconnect()
        {
            if (retryWhenOnline && artworkConnection.Online && visible && !loading && !closed)
                _ = LoadArtwork(afterReconnect: true);
        }

        async Task LoadArtwork(bool afterReconnect)
        {
            retryWhenOnline = false;
            loading = true;
            bool startedOnline = artworkConnection.Online;
            int disconnects = artworkConnection.Disconnects;
            try
            {
                var result = await covers.Get(course.Cover, Covers.RequestWidth(
                    (int)Math.Ceiling(frame.Width * (image.XamlRoot?.RasterizationScale ?? 1))));
                if (closed) return;
                if (result is not null) image.Source = result;
                else
                {
                    ShowFallback();
                    // The connection may have already recovered while this request was finishing.
                    retryWhenOnline = !afterReconnect &&
                        (!startedOnline || !artworkConnection.Online || disconnects != artworkConnection.Disconnects);
                }
            }
            finally { loading = false; }
            RetryAfterReconnect();
        }
    }
}
