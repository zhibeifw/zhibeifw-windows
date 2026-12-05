using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;

namespace Zhibei.Desktop;

internal sealed partial class MainWindow
{
    bool backgroundChecking;
    bool updateDialogOpen;
    Window? aboutWindow;
    FrameworkElement? aboutContent;

    void ShowAbout()
    {
        if (aboutWindow is not null) { aboutWindow.Activate(); return; }
        var form = new StackPanel { Spacing = 6, Margin = new Thickness(14, 0, 14, 0) };
        StackPanel Group(string title)
        {
            var label = Text(title, 14, FontWeights.SemiBold);
            label.Margin = new Thickness(0, 8, 0, 0);
            form.Children.Add(label);
            var rows = new StackPanel();
            form.Children.Add(new Border
            {
                Child = rows, Padding = new Thickness(12, 4, 12, 4), CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1), BorderBrush = ThemeBrush("CardStrokeColorDefaultBrush", "separator"),
                Background = ThemeBrush("CardBackgroundFillColorDefaultBrush", "backgroundSecondary"),
            });
            return rows;
        }
        var settings = Group("设置");
        AddSetting(settings, "清除缓存", "清除", "drive", () =>
        {
            try { covers.Clear(); return Task.FromResult("已清除"); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { return Task.FromResult("清除失败"); }
        });
        AddSetting(settings, "刷新网络线路", "刷新", "refresh", RefreshRoutes, "正在检测…");
        if (!AppDistribution.StoreManaged)
            AddSetting(settings, "检查更新", "检查", "refresh", () => CheckUpdate(true), "正在检查…");

        var links = Group("关于");
        foreach (var (label, caption, glyph, url) in new[] { ("联系", "hello@zhibeifw.com", "email", "mailto:hello@zhibeifw.com"),
            ("隐私政策", "打开", "privacy", "https://zhibeifw.com/privacy"),
            ("源代码", "打开", "code", "https://github.com/zhibeifw/zhibeifw-windows") })
            AddSetting(links, label, caption, glyph, async () =>
                await Windows.System.Launcher.LaunchUriAsync(new Uri(url)) ? caption : "无法打开");

        var version = Text($"智悲佛网\n{AppDistribution.AboutVersion}", 12);
        version.TextWrapping = TextWrapping.Wrap;
        version.Foreground = ThemeBrush("TextFillColorSecondaryBrush", "labelSecondary");
        version.TextAlignment = TextAlignment.Center;
        version.Margin = new Thickness(0, 16, 0, 0);
        var layout = new Grid { Margin = new Thickness(24) };
        layout.RowDefinitions.Add(new RowDefinition { Height = Flexible });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.Children.Add(new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Grid.SetRow(version, 1);
        layout.Children.Add(version);
        var body = new Border
        {
            Child = layout, RequestedTheme = ElementTheme.Light, Language = "zh-CN",
            Background = ThemeBrush("SolidBackgroundFillColorBaseBrush", "backgroundSecondary"),
        };
        var window = new Window { Title = "关于智悲佛网", Content = body };
        aboutWindow = window;
        aboutContent = body;
        window.Closed += (_, _) => { aboutWindow = null; aboutContent = null; };
        var native = window.AppWindow;
        native.SetIcon(Path.Combine(AppContext.BaseDirectory, "App.ico"));
        var parent = AppWindow;
        var scale = shell.XamlRoot.RasterizationScale;
        int width = (int)Math.Round(468 * scale), height = (int)Math.Round(560 * scale);
        native.IsShownInSwitchers = false;
        if (native.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsResizable = presenter.IsMaximizable = presenter.IsMinimizable = false;
        }
        SetWindowOwner(WinRT.Interop.WindowNative.GetWindowHandle(window), -8, WinRT.Interop.WindowNative.GetWindowHandle(this));
        native.MoveAndResize(new Windows.Graphics.RectInt32(parent.Position.X + (parent.Size.Width - width) / 2,
            parent.Position.Y + (parent.Size.Height - height) / 2, width, height));
        window.Activate();
    }

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    static extern nint SetWindowOwner(nint window, int index, nint owner);

    void AddSetting(StackPanel group, string label, string action, string glyph, Func<Task<string>> perform, string? busy = null)
    {
        var row = new Grid { ColumnSpacing = 12, Margin = new Thickness(0, 5, 0, 5) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = Text(label, 14);
        title.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(title);
        var caption = Text(action, 14);
        caption.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetLiveSetting(caption, AutomationLiveSetting.Polite);
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        content.Children.Add(glyph switch
        {
            "drive" => StrokeIcon("M3,14 L5.8,5 H18.2 L21,14 V18 Q21,20 19,20 H5 Q3,20 3,18 Z M3,14 H21 M15,17 H18", 16),
            "email" => StrokeIcon("M3,5 H21 V19 H3 Z M3.5,5.8 L12,12.5 L20.5,5.8", 16),
            "privacy" => StrokeIcon("M7.7,12.7 V6.5 Q7.7,4.4 9.8,5.2 V11 V3.8 Q10.8,1.9 12.2,3.6 V11 V3.2 Q13.6,1.5 14.8,3.4 V11 V5.4 Q16.3,3.8 17.3,5.6 V12 L18.6,9 Q20.7,7.4 20.5,10 L19,16 Q18,21.5 13,21.5 Q9.4,21.5 7.4,18.4 L3.8,13 Q3.2,10.7 5.1,11 Z", 16),
            "code" => StrokeIcon("M7,7 L2.5,12 L7,17 M17,7 L21.5,12 L17,17 M14.5,4 L9.5,20", 16),
            _ => Icon(glyph, 16),
        });
        content.Children.Add(caption);
        var button = new Button { Content = content, MinWidth = 64, Padding = new Thickness(8, 2, 8, 2) };
        AutomationProperties.SetName(button, label);
        button.Click += async (_, _) =>
        {
            button.IsEnabled = false;
            if (busy is not null) SetStatus(busy);
            try { SetStatus(await perform()); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception)
            { SetStatus("操作失败"); }
            finally { button.IsEnabled = true; }

            void SetStatus(string status)
            {
                caption.Text = status;
                AutomationProperties.SetHelpText(button, status);
            }
        };
        Grid.SetColumn(button, 1);
        row.Children.Add(button);
        group.Children.Add(row);
    }

    async Task<string> RefreshRoutes()
    {
        await refreshGate.WaitAsync();
        try
        {
            if (closed) return "暂时无法连接";
            var route = await network.RefreshRoutes(lifetime.Token);
            if (route == RouteStatus.Unavailable) return "暂时无法连接";
            await RefreshCatalog(fromRouteCheck: true);
            return route == RouteStatus.Unchanged ? "线路正常" : "已切换到备用线路，连接正常";
        }
        catch (OperationCanceledException) when (closed) { return "暂时无法连接"; }
        finally { refreshGate.Release(); }
    }

    async Task BackgroundUpdate()
    {
        if (backgroundChecking || DateTimeOffset.UtcNow - lastUpdateCheck < TimeSpan.FromHours(24)) return;
        backgroundChecking = true;
        try { await CheckUpdate(false); }
        finally { backgroundChecking = false; }
    }

    async Task<string> CheckUpdate(bool manual)
    {
        WindowsUpdateResult result;
        try { result = await updates.Check(manual, DateTimeOffset.UtcNow, lifetime.Token); }
        catch (OperationCanceledException) when (closed) { return "检查失败"; }
        if (closed || result.Status == WindowsUpdateStatus.Failed) return "检查失败";
        lastUpdateCheck = DateTimeOffset.UtcNow;
        bool old = result.Status == WindowsUpdateStatus.Outdated;
        outdated = old ? result.Release : null;
        RenderHeader();
        if (result.ShowDialog && result.Release is { } release)
            _ = OfferUpdate(release, old, manual ? aboutContent?.XamlRoot : null);
        return result.Status switch
        {
            WindowsUpdateStatus.Available => $"有新版本 {result.Release!.LatestVersion}",
            WindowsUpdateStatus.Outdated => "版本过旧，请更新",
            _ => "已是最新版本",
        };
    }

    async Task OfferUpdate(WindowsUpgrade release, bool old, XamlRoot? root = null)
    {
        if (closed || updateDialogOpen || confirmationOpen) return;
        updateDialogOpen = true;
        try
        {
            var dialog = new ContentDialog
            {
                XamlRoot = root ?? shell.XamlRoot,
                Title = $"发现新版本 {release.LatestVersion}",
                Content = old ? "此版本过旧，已无法获得最新的内容更新。下载完成后，可以打开安装包更新。"
                    : "下载完成后，可以打开安装包更新。",
                PrimaryButtonText = "立刻更新",
                CloseButtonText = old ? "关闭" : "稍后提醒",
            };
            if (await dialog.ShowAsync() == ContentDialogResult.Primary && !closed)
                await DownloadUpdate(release, dialog.XamlRoot);
            else if (!closed && !old)
            {
                try { updates.RemindLater(release.LatestVersion, DateTimeOffset.UtcNow); }
                catch (IOException error) { Trace.TraceWarning(error.Message); }
            }
        }
        finally { updateDialogOpen = false; }
    }

    async Task OpenUpdate(WindowsUpgrade release)
    {
        if (AppDistribution.StoreManaged)
        {
            await Windows.System.Launcher.LaunchUriAsync(AppDistribution.StorePage);
            return;
        }
        if (closed || updateDialogOpen || confirmationOpen) return;
        updateDialogOpen = true;
        try { await DownloadUpdate(release, shell.XamlRoot); }
        finally { updateDialogOpen = false; }
    }

    async Task DownloadUpdate(WindowsUpgrade release, XamlRoot root)
    {
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var message = Text("正在下载安装包…", 14);
        var progress = new ProgressBar { Maximum = 100, IsIndeterminate = true };
        AutomationProperties.SetName(progress, "下载进度");
        var content = new StackPanel { Spacing = Number("space", "cardGap") };
        content.Children.Add(message);
        content.Children.Add(progress);
        var dialog = new ContentDialog
        {
            XamlRoot = root,
            Title = "下载更新",
            Content = content,
            CloseButtonText = "取消",
            PrimaryButtonText = "打开安装包",
            IsPrimaryButtonEnabled = false,
        };

        var source = network.UriFor(release.ExePath);
        Task<string?>? download = null;
        dialog.Opened += (_, _) => download = FetchUpdate(source, dialog, message, progress, cancellation.Token);
        dialog.PrimaryButtonClick += (_, args) =>
        {
            if (download is not { IsCompletedSuccessfully: true, Result: { } installer }) { args.Cancel = true; return; }
            try { Process.Start(new ProcessStartInfo(installer) { UseShellExecute = true }); }
            catch (Win32Exception)
            {
                args.Cancel = true;
                message.Text = "无法打开安装包，请检查系统提示或稍后重试。";
            }
        };
        var result = ContentDialogResult.None;
        try { result = await dialog.ShowAsync(); }
        finally
        {
            cancellation.Cancel();
            _ = FinishDownload(download, cancellation, result == ContentDialogResult.Primary);
        }
    }

    static async Task FinishDownload(Task<string?>? download, CancellationTokenSource cancellation, bool opened)
    {
        using (cancellation)
        {
            if (download is not null && await download is { } installer && !opened)
                DeleteUpdateFolder(Path.GetDirectoryName(installer));
        }
    }

    async Task<string?> FetchUpdate(Uri source, ContentDialog dialog, TextBlock message, ProgressBar bar, CancellationToken token)
    {
        DirectoryInfo? directory = null;
        bool complete = false;
        try
        {
            directory = Directory.CreateTempSubdirectory("ZhibeiFWUpdate-");
            var installer = Path.Combine(directory.FullName, Path.GetFileName(source.LocalPath));
            var progress = new Progress<int?>(value =>
            {
                if (token.IsCancellationRequested || bar.Visibility != Visibility.Visible) return;
                bar.IsIndeterminate = !value.HasValue;
                if (value.HasValue) bar.Value = value.Value;
                message.Text = value.HasValue ? $"正在下载安装包… {value}%" : "正在下载安装包…";
            });
            await using (var file = new FileStream(installer, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 65536, true))
            {
                await network.DownloadInstaller(source, file, progress, token);
                file.Position = 0;
                if (file.ReadByte() != 'M' || file.ReadByte() != 'Z') throw new InvalidDataException("安装包格式无效");
            }

            token.ThrowIfCancellationRequested();
            bar.Visibility = Visibility.Collapsed;
            message.Text = "正在检查安装包…";
            await RecordUpdateOrigin(installer, source);
            token.ThrowIfCancellationRequested();
            complete = true;
            message.Text = "安装包已下载。打开后按系统提示完成更新。";
            dialog.CloseButtonText = "关闭";
            dialog.IsPrimaryButtonEnabled = true;
            return installer;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error) when (error is IOException or HttpRequestException or InvalidDataException or
            UnauthorizedAccessException or COMException or OperationCanceledException)
        {
            if (!token.IsCancellationRequested)
            {
                bar.Visibility = Visibility.Collapsed;
                message.Text = "无法下载安装包，请稍后重试。";
                dialog.CloseButtonText = "关闭";
            }
        }
        finally { if (!complete) DeleteUpdateFolder(directory?.FullName); }
        return null;
    }

    static async Task RecordUpdateOrigin(string installer, Uri source)
    {
        var controller = DispatcherQueueController.CreateOnDedicatedThread();
        var result = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            if (!controller.DispatcherQueue.TryEnqueue(() =>
            {
                try { InstallerOrigin.RecordInternetSource(installer, source); result.SetResult(); }
                catch (Exception error) { result.SetException(error); }
            })) throw new IOException("无法检查安装包");
            await result.Task;
        }
        finally { await controller.ShutdownQueueAsync(); }
    }

    static void DeleteUpdateFolder(string? directory)
    {
        if (directory is null) return;
        try { Directory.Delete(directory, recursive: true); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Trace.TraceWarning(error.Message); }
    }
}
