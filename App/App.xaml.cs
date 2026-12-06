using System.IO;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Text.Json;

namespace Zhibei.Desktop;

public partial class App : Application
{
    InstanceActivation? activation;

    void OnStartup(object sender, StartupEventArgs args)
    {
        try
        {
            string? address = args.Args is [var link] ? link : null;
            string? courseId = address is null ? null : CourseLink.Parse(address);
            if (args.Args.Length > 0 && courseId is null) { Shutdown(); return; }
            activation = InstanceActivation.Start(address);
            if (activation is null) { Shutdown(); return; }
            _ = activation.Listen(id => Dispatcher.InvokeAsync(() => (MainWindow as MainWindow)?.OpenCourseLink(id)));

            using var design = JsonDocument.Parse(typeof(App).Assembly.GetManifestResourceStream("design.json")!);
            var root = design.RootElement;
            var component = root.GetProperty("component");
            var colors = root.GetProperty("color");
            foreach (var key in new[] { "appNoticeBackground", "appNoticeForeground", "appNoticeLink" })
                Resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colors.GetProperty(key).GetProperty("light").GetString())!);
            var banner = component.GetProperty("banner");
            var notice = component.GetProperty("appNotice");
            Resources["NoticeRadius"] = new CornerRadius(banner.GetProperty("radius").GetDouble());
            Resources["NoticeHeight"] = banner.GetProperty("height").GetDouble();
            double noticePaddingH = banner.GetProperty("paddingH").GetDouble();
            double noticePaddingV = notice.GetProperty("paddingV").GetDouble();
            Resources["NoticePadding"] = new Thickness(noticePaddingH, noticePaddingV, noticePaddingH, noticePaddingV);
            double compactPaddingV = notice.GetProperty("compactPaddingV").GetDouble();
            double actionGap = notice.GetProperty("actionGap").GetDouble();
            Resources["AppNoticePadding"] = new Thickness(noticePaddingH, compactPaddingV, 0, compactPaddingV);
            Resources["AppNoticeWrappedPadding"] = new Thickness(0, noticePaddingV, actionGap, noticePaddingV);
            Resources["AppNoticeActionMargin"] = new Thickness(actionGap, 0, notice.GetProperty("inlineCloseGap").GetDouble(), 0);
            Resources["AppNoticeActionPadding"] = new Thickness(actionGap, 0, actionGap, 0);
            Resources["AppNoticeControlSize"] = notice.GetProperty("controlSize").GetDouble();
            Resources["NoticeMargin"] = new Thickness(0, 0, 0, banner.GetProperty("bottomGap").GetDouble());
            Resources["NoticeActionMargin"] = new Thickness(notice.GetProperty("actionGap").GetDouble(), 0, 0, 0);
            Resources["NoticeCloseIconSize"] = notice.GetProperty("closeIconSize").GetDouble();
            var fontStyles = root.GetProperty("font").GetProperty("style");
            foreach (var role in new[] { "bannerText", "bannerAction", "appNoticeText", "appNoticeAction" })
            {
                var font = fontStyles.GetProperty(role);
                Resources[role + ".Size"] = font.GetProperty("size").GetDouble();
                Resources[role + ".LineHeight"] = font.GetProperty("lineHeight").GetDouble();
                Resources[role + ".Weight"] = FontWeight.FromOpenTypeWeight(font.GetProperty("weight").GetInt32());
            }
            foreach (var setting in component.GetProperty("audioWaveform").EnumerateObject())
                Resources["Spectrum." + setting.Name] = setting.Value.GetDouble();
            Resources["TileRadius"] = new CornerRadius(root.GetProperty("radius").GetProperty("tile").GetDouble());
            Resources["LargeCardWidth"] = component.GetProperty("vision").GetProperty("largeCardWidth").GetDouble();
            Resources["FadeDuration"] = new Duration(TimeSpan.FromMilliseconds(root.GetProperty("motion").GetProperty("fadeMs").GetDouble()));
            var miniPlayer = component.GetProperty("windowsMiniPlayer");
            double PlayerSize(string key) => miniPlayer.GetProperty(key).GetDouble();
            foreach (var value in miniPlayer.EnumerateObject().Where(value => value.Value.ValueKind == JsonValueKind.Number))
                Resources["Player." + value.Name] = value.Value.GetDouble();
            Resources["PlayerPadding"] = new Thickness(PlayerSize("padding"), PlayerSize("verticalPadding"), PlayerSize("padding"), PlayerSize("verticalPadding"));
            Resources["PlayerInfoMargin"] = new Thickness(PlayerSize("infoLeadingSpace"), 0, PlayerSize("infoTrailingSpace"), 0);
            Resources["PlayerCoverMargin"] = new Thickness(0, 0, PlayerSize("artworkGap"), 0);
            Resources["PlayerControlMargin"] = new Thickness(PlayerSize("controlSpacing"), 0, 0, 0);
            Resources["PlayerSeekRow"] = new GridLength(PlayerSize("seekAreaHeight"));
            Resources["PlayerGlassCorner"] = new CornerRadius(PlayerSize("glassRadius"));
            Resources["PlayerGlassBleed"] = new Thickness(-2 * PlayerSize("glassBlur"));
            var compact = miniPlayer.GetProperty("compact");
            double CompactPlayerSize(string key) => compact.GetProperty(key).GetDouble();
            Resources["Player.compactWidth"] = CompactPlayerSize("belowWidth");
            Resources["Player.compactControlSize"] = CompactPlayerSize("controlSize");
            Resources["Player.compactRateWidth"] = CompactPlayerSize("rateWidth");
            Resources["PlayerCompactPadding"] = new Thickness(CompactPlayerSize("padding"), PlayerSize("verticalPadding"), CompactPlayerSize("padding"), PlayerSize("verticalPadding"));
            Resources["PlayerCompactInfoMargin"] = new Thickness(CompactPlayerSize("infoLeadingSpace"), 0, CompactPlayerSize("infoTrailingSpace"), 0);
            var palette = root.GetProperty("contentPalette");
            Resources["CategoryColors"] = palette.GetProperty("colors").EnumerateArray()
                .Concat(palette.GetProperty("categoryExtraColors").EnumerateArray()).Select(c => c.GetString()!).ToArray();
            double pageMargin = root.GetProperty("space").GetProperty("pageMargin").GetDouble();
            Resources["PageMargin"] = new Thickness(pageMargin);
            Resources["ScrollContentInset"] = new Thickness(0, 0, pageMargin, 0);
            Resources["ControlGap"] = new Thickness(0, 0, root.GetProperty("space").GetProperty("searchBarInset").GetDouble(), 0);
            Resources["Rates"] = root.GetProperty("ratePicker").GetProperty("rates").EnumerateArray().Select(v => v.GetDouble()).ToArray();
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZhibeiFW");
            Directory.CreateDirectory(dir);
            var window = new MainWindow(dir, courseId) { Language = XmlLanguage.GetLanguage("zh-CN") };
            MainWindow = window;
            window.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show("无法启动智悲佛网。\n" + ex.Message, "智悲佛网", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        activation?.Dispose();
        base.OnExit(e);
    }
}
