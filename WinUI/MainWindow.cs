using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Zhibei.Desktop;

internal sealed partial class MainWindow : Window
{
    static readonly JsonElement Design = ReadDesign();
    static readonly JsonElement Icons = ReadJson("catalog-icons.json");
    static string Version => AppDistribution.Version;
    readonly CancellationTokenSource lifetime = new();
    readonly HttpClient http = new(new HttpClientHandler { UseCookies = false });
    readonly SemaphoreSlim refreshGate = new(1);
    readonly Store store;
    readonly ContentService network;
    readonly Player player;
    readonly PlaybackSpectrum spectrum;
    SpectrumBars? activeSpectrum;
    CoursePill? activePill;
    readonly Covers covers;
    readonly CoverConnection artworkConnection;
    readonly CatalogRecovery catalogRecovery;
    readonly WindowsUpdateChecker updates;
    readonly StackPanel page = new() { Spacing = Number("space", "cardGap") };
    readonly StackPanel header = new();
    readonly Grid shell = new()
    {
        RequestedTheme = ElementTheme.Light,
        KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden,
    };
    readonly Grid playerBar = new();
    readonly LoadingSpinner loadingAudio = new(18);
    readonly TextBlock trackTitle = Text("", 14, FontWeights.SemiBold);
    readonly TextBlock trackCourse = Text("", 12);
    readonly TextBlock elapsed = Text("", 12);
    readonly TextBlock remaining = Text("", 12);
    readonly Slider timeline = new() { Minimum = 0, Maximum = 1, StepFrequency = 1, IsEnabled = false };
    readonly Button toggle = new();
    readonly Button rewind = new();
    readonly Button forward = new();
    readonly Button rate = new();
    readonly Button sleep = new();
    readonly Button more = new();
    readonly ContentControl trackCover = new();
    Border playerFrame = null!;
    string? displayedTrackCover;
    readonly Dictionary<string, TrackRow> courseRows = new(StringComparer.Ordinal);
    readonly Stack<Location> history = new();
    readonly ScrollViewer viewport = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    readonly Microsoft.UI.Dispatching.DispatcherQueueTimer searchDelay;
    Catalog catalog = new();
    Location location = new("主页");
    AppNotice? notice;
    WindowsUpgrade? outdated;
    DateTime lastSync;
    DateTimeOffset lastUpdateCheck;
    bool notificationPending;
    bool checkedInitialLoad;
    bool dismissedOutdated;
    bool confirmationOpen;
    string refreshMessage = "";
    bool sleepOn;
    bool settingTimeline;
    bool settingSearch;
    bool closed;

    int renderNumber;
    sealed record Location(string Label, string Key = "", bool Reverse = false, string Parent = "", string Query = "");
    Course? FindCourse(string id) => catalog.Courses.Find(item => item.Id == id);

    public MainWindow(string? launchCourse)
    {
        Title = "智悲佛网";
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "App.ico"));
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1180, 780));
        SystemBackdrop = new MicaBackdrop();
        shell.Language = "zh-CN";
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZhibeiFW");
        Directory.CreateDirectory(directory);
        store = new Store(Path.Combine(directory, "zhibeifw.db"), out var cached);
        network = new ContentService(store, http);
        covers = new Covers(network, Path.Combine(directory, "covers"), lifetime.Token);
        var dispatcher = DispatcherQueue;
        artworkConnection = new(work => dispatcher.TryEnqueue(() => work()));
        catalogRecovery = new(artworkConnection, refreshGate, lifetime.Token, () => RefreshCatalog(reconnected: true));
        artworkConnection.Reconnected += () => _ = catalogRecovery.Retry();
        updates = new WindowsUpdateChecker(store, network, Version, AppDistribution.StoreManaged);
        player = new Player(store, network, DispatcherQueue, lifetime.Token);
        spectrum = new(bands => activeSpectrum?.SetLevels(bands), work => DispatcherQueue.TryEnqueue(() => work()));
        player.Changed += UpdatePlayer;
        player.ProgressChanged += UpdateRows;
        player.PlaybackFailed += removed => _ = ShowPlaybackMessage(player.Error, removed ? null : player.Episode);
        searchDelay = DispatcherQueue.CreateTimer();
        searchDelay.Interval = TimeSpan.FromMilliseconds(300);
        searchDelay.IsRepeating = false;
        searchDelay.Tick += (_, _) => { if (location.Label == "搜索") Render(); };

        BuildShell();
        AddShortcut(VirtualKey.Left, VirtualKeyModifiers.Menu, Back);
        AddShortcut(VirtualKey.F, VirtualKeyModifiers.Control, () =>
        {
            SetSidebarVisible(true);
            searchBox.Focus(FocusState.Keyboard);
            searchBox.SelectAll();
        });
        AddShortcut(VirtualKey.P, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, () =>
        {
            if (player.Course is { } current) Go(new Location("课程", current.Id));
        }, () => !SearchHasFocus());
        AddShortcut(VirtualKey.Left, VirtualKeyModifiers.Control, () => player.Seek(player.Position - 15), () => !SearchHasFocus());
        AddShortcut(VirtualKey.Right, VirtualKeyModifiers.Control, () => player.Seek(player.Position + 30), () => !SearchHasFocus());
        AddShortcut(VirtualKey.Space, VirtualKeyModifiers.None, player.Toggle, () =>
            player.Course is not null && FocusManager.GetFocusedElement(shell.XamlRoot) is not (TextBox or Button or Slider or ListViewItem));
        BuildPlayer();
        Content = shell;

        if (cached.Raw.Length > 0)
        {
            try { catalog = Catalog.Parse(cached.Raw); }
            catch (Exception e) when (e is InvalidDataException or JsonException or ArgumentException or InvalidOperationException) { }
        }
        if (catalog.Courses.Count == 0) refreshMessage = "正在准备内容…";
        if (launchCourse is not null)
        {
            history.Push(location);
            location = new("课程", launchCourse);
        }
        Render();
        shell.Loaded += async (_, _) =>
        {
            if (checkedInitialLoad) return;
            checkedInitialLoad = true;
            await Task.WhenAll(Refresh(), BackgroundUpdate());
        };
        Activated += async (_, e) =>
        {
            if (!checkedInitialLoad || closed) return;
            if (e.WindowActivationState == WindowActivationState.Deactivated) player.Save();
            else await Task.WhenAll(DateTime.UtcNow - lastSync >= TimeSpan.FromMinutes(1) ? Refresh() : Task.CompletedTask,
                BackgroundUpdate());
        };
        Closed += (_, _) =>
        {
            closed = true;
            artworkConnection.Dispose();
            aboutWindow?.Close();
            searchDelay.Stop();
            lifetime.Cancel();
            spectrum.SetActive(false);
            player.Dispose();
            http.Dispose();
            store.Dispose();
        };
    }

    bool SearchHasFocus() => FocusManager.GetFocusedElement(shell.XamlRoot) is TextBox;

    void AddShortcut(VirtualKey key, VirtualKeyModifiers modifiers, Action action, Func<bool>? enabled = null)
    {
        var shortcut = new KeyboardAccelerator { Key = key, Modifiers = modifiers };
        shortcut.Invoked += (_, e) =>
        {
            if (enabled?.Invoke() == false) return;
            action();
            e.Handled = true;
        };
        shell.KeyboardAccelerators.Add(shortcut);
    }

    internal void OpenCourseLink(string? course)
    {
        if (closed) return;
        if (course is not null) Go(new("课程", course));
        if (AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter &&
            presenter.State == Microsoft.UI.Windowing.OverlappedPresenterState.Minimized)
            presenter.Restore();
        Activate();
    }

    void Back()
    {
        if (history.TryPop(out var previous)) Go(previous, false);
    }
    void Go(Location next, bool saveHistory = true)
    {
        if (next == location) return;
        if (saveHistory) history.Push(location);
        searchDelay.Stop();
        location = next;
        settingSearch = true;
        searchBox.Text = next.Label == "搜索" ? next.Key : next.Query;
        settingSearch = false;
        SelectSidebar();
        Render();
    }

    async Task Refresh(bool userInitiated = false)
    {
        if (!refreshGate.Wait(0)) return;
        try { if (!closed) await RefreshCatalog(userInitiated: userInitiated); }
        finally { refreshGate.Release(); }
    }

    async Task RefreshCatalog(bool fromRouteCheck = false, bool userInitiated = false, bool reconnected = false)
    {
        bool initial = catalog.Categories.Count == 0;
        bool onlineAtStart = artworkConnection.Online;
        int disconnectsAtStart = artworkConnection.Disconnects;
        try
        {
            Catalog? next;
            int attempt = 1;
            while (true)
            {
                if (initial && !fromRouteCheck)
                {
                    startAttempt = attempt;
                    refreshMessage = "正在准备内容…";
                    UpdateStartupScreen();
                }
                try
                {
                    next = await network.RefreshCatalog(store.ReadCatalog().Tag, lifetime.Token, StartNoticeRefresh);
                    break;
                }
                catch (Exception e) when (initial && !fromRouteCheck && !reconnected && attempt < 3 && !closed &&
                    e is (IOException or HttpRequestException or JsonException or OperationCanceledException))
                {
                    await Task.Delay(TimeSpan.FromSeconds(2 * attempt++), lifetime.Token);
                }
            }
            if (closed) return;
            catalogRecovery.Succeeded();
            bool statusChanged = refreshMessage.Length > 0;
            if (next is not null) catalog = next;
            refreshMessage = "";
            if (next is not null || fromRouteCheck) Render();
            else if (statusChanged) RenderHeader();
        }
        catch (Exception e) when (e is HttpRequestException or IOException or JsonException or InvalidDataException or
            OperationCanceledException or ArgumentException or InvalidOperationException)
        {
            if (closed) return;
            if (e is HttpRequestException or IOException or OperationCanceledException)
                catalogRecovery.Failed(onlineAtStart, disconnectsAtStart);
            if (fromRouteCheck) return;
            refreshMessage = initial ? "暂时无法连接" :
                e is not (JsonException or InvalidDataException) &&
                    (userInitiated || System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable())
                    ? "加载新内容失败" : "";
            if (initial) Render(); else RenderHeader();
        }
        finally { lastSync = DateTime.UtcNow; }
    }

    void StartNoticeRefresh(string origin)
    {
        if (!notificationPending) _ = LoadNotice(origin);
    }

    async Task LoadNotice(string origin)
    {
        notificationPending = true;
        try
        {
            var current = await network.ReadAppNotice(origin, lifetime.Token);
            if (closed) return;
            notice = current;
            RenderHeader();
        }
        finally { notificationPending = false; }
    }

    void RenderHeader()
    {
        header.Children.Clear();
        header.Visibility = Visibility.Collapsed;
        backButton.Visibility = history.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        clearRecentButton.Visibility = location.Label == "最近播放" ? Visibility.Visible : Visibility.Collapsed;
        var heading = location.Label == "课程" ? FindCourse(location.Key)?.Title ?? store.SavedCourseTitle(location.Key) ?? "课程" :
            location.Label == "分类详情" ? catalog.Categories.Find(item => item.Id == location.Key)?.Name ?? "分类" : location.Label;
        headingText.Text = heading;
        if (location.Label != "主页") return;
        if (refreshMessage == "加载新内容失败")
        {
            var status = Text("无法更新，显示的是上一次更新的内容", 14);
            status.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetLiveSetting(status, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
            var group = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            group.Children.Add(status);
            group.Children.Add(MakeButton("重试", "重试加载", () => _ = Refresh(userInitiated: true)));
            header.Children.Add(group);
            header.Visibility = Visibility.Visible;
        }
        if (outdated is { } release && !dismissedOutdated)
        {
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            actions.Children.Add(MakeButton("关闭", "关闭版本过旧提示", () => { dismissedOutdated = true; RenderHeader(); }));
            actions.Children.Add(MakeButton("更新", "更新 Windows 版", () => _ = OpenUpdate(release)));
            var old = Row();
            var message = Text("此版本过旧，已无法获得最新的内容更新，请更新应用", Number("font", "style", "bannerText", "size"));
            message.LineHeight = Number("font", "style", "bannerText", "lineHeight");
            message.VerticalAlignment = VerticalAlignment.Center;
            old.Children.Add(message);
            Grid.SetColumn(actions, 1);
            old.Children.Add(actions);
            header.Children.Add(new Border
            {
                Child = old, MinHeight = Number("component", "banner", "height"),
                Padding = new Thickness(Number("component", "banner", "paddingH"), Number("component", "appNotice", "paddingV"),
                    Number("component", "banner", "paddingH"), Number("component", "appNotice", "paddingV")),
                CornerRadius = new CornerRadius(Number("component", "banner", "radius")),
                Background = ThemeBrush("CardBackgroundFillColorDefaultBrush", "backgroundSecondary"),
            });
            header.Visibility = Visibility.Visible;
        }
        if (notice is not { } current || store.Setting("appNotice.dismissed." + current.DismissalKey) == "1") return;
        var banner = new Grid
        {
            ColumnSpacing = Number("component", "appNotice", "inlineCloseGap"),
            MinHeight = Number("component", "appNotice", "controlSize") + 2 * Number("component", "appNotice", "compactPaddingV"),
            Padding = new Thickness(Number("component", "banner", "paddingH"),
                Number("component", "appNotice", "compactPaddingV"), 0, Number("component", "appNotice", "compactPaddingV")),
            Background = Color("appNoticeBackground"),
        };
        banner.ColumnDefinitions.Add(new ColumnDefinition { Width = Flexible });
        banner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        banner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var body = Text("", Number("font", "style", "appNoticeText", "size"));
        body.LineHeight = Number("font", "style", "appNoticeText", "lineHeight");
        body.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        body.VerticalAlignment = VerticalAlignment.Center;
        body.Foreground = Color("appNoticeForeground");
        body.Inlines.Add(new Run { Text = current.Message });
        if (current.Link is { } link)
        {
            double controlSize = Number("component", "appNotice", "controlSize");
            double actionGap = Number("component", "appNotice", "actionGap");
            double fontSize = Number("font", "style", "appNoticeAction", "size");
            var label = Text(link.Label, fontSize, FontWeights.SemiBold);
            label.LineHeight = Number("font", "style", "appNoticeAction", "lineHeight");
            label.Foreground = Color("appNoticeLink");
            var open = MakeButton(label, link.Label, () => _ = Windows.System.Launcher.LaunchUriAsync(link.Url));
            ClearHoverChrome(open);
            open.MinWidth = open.MinHeight = controlSize;
            open.Padding = new Thickness(actionGap, 0, actionGap, 0);
            open.Visibility = Visibility.Collapsed;
            Grid.SetColumn(open, 1);
            banner.Children.Add(open);

            var measureBody = Text(current.Message, body.FontSize);
            measureBody.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            label.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            double labelWidth = label.DesiredSize.Width;
            bool? wasCompact = null;
            banner.SizeChanged += (_, args) =>
            {
                double available = args.NewSize.Width - banner.Padding.Left - controlSize - banner.ColumnSpacing;
                bool compact = current.Message.IndexOfAny(['\r', '\n']) < 0 && link.Label.IndexOfAny(['\r', '\n']) < 0 &&
                    measureBody.DesiredSize.Width + Math.Max(controlSize, labelWidth + 2 * actionGap) + banner.ColumnSpacing <= available;
                if (wasCompact == compact) return;
                wasCompact = compact;
                open.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
                body.Padding = compact ? new Thickness(0) : new Thickness(0, Number("component", "appNotice", "paddingV"),
                    actionGap, Number("component", "appNotice", "paddingV"));
                body.Inlines.Clear();
                body.Inlines.Add(new Run { Text = current.Message });
                if (compact) return;
                body.Inlines.Add(new Run { Text = " " });
                var inline = new Hyperlink { NavigateUri = link.Url, Foreground = label.Foreground, UnderlineStyle = UnderlineStyle.None };
                string inlineLabel = labelWidth <= available - actionGap
                    ? System.Text.RegularExpressions.Regex.Replace(link.Label, "(?<=[\\u4e00-\\u9fff])(?=[\\u4e00-\\u9fff])", "\u2060") : link.Label;
                inline.Inlines.Add(new Run { Text = inlineLabel, FontSize = fontSize, FontWeight = label.FontWeight });
                body.Inlines.Add(inline);
            };
        }
        banner.Children.Add(body);
        var dismiss = MakeButton(Text("×", Number("component", "appNotice", "closeIconSize")), "关闭公告", () =>
        {
            store.Set("appNotice.dismissed." + current.DismissalKey, "1");
            RenderHeader();
        });
        ClearButtonChrome(dismiss);
        dismiss.Width = dismiss.Height = Number("component", "appNotice", "controlSize");
        dismiss.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(dismiss, 2);
        banner.Children.Add(dismiss);
        header.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(Number("component", "banner", "radius")),
            Background = banner.Background,
            Child = banner,
        });
        header.Visibility = Visibility.Visible;
        banner.Background = null;
    }

    void Render()
    {
        if (closed) return;
        int render = ++renderNumber;
        RenderHeader();
        page.Children.Clear();
        courseRows.Clear();
        activeSpectrum = null;
        activePill = null;
        spectrum.SetActive(false);
        viewport.ChangeView(null, 0, null, true);
        page.MaxWidth = location.Label == "课程" ? DesktopSize("courseMaxWidth") : double.PositiveInfinity;
        page.Spacing = location.Label is "主页" or "课程" ? 0 : Number("space", "cardGap");
        UpdateBottomInset();
        if (UpdateStartupScreen()) return;
        if (location.Label == "主页")
        {
            Shelf("新课程", catalog.Courses.Where(c => c.Status == "ongoing").OrderByDescending(c => c.Updated)
                .Take(10).Select(c => (c, c.Episodes.LastOrDefault()?.Title ?? "")));
            Shelf("编辑精选", catalog.Featured.Select(f => (FindCourse(f.CourseId), f.Title))
                .Where(item => item.Item1 != null).Select(item => (item.Item1!, item.Title)));
            foreach (var category in catalog.Categories)
            {
                var categoryId = category.Id;
                Shelf(category.Name, catalog.Courses.Where(c => c.Category == categoryId).Take(10).Select(c => (c, "")),
                    () => Go(new("分类详情", categoryId)));
            }
        }
        else if (location.Label == "分类")
        {
            ShowCategories();
        }
        else if (location.Label == "分类详情")
        {
            CourseList(catalog.Courses.Where(c => c.Category == location.Key));
        }
        else if (location.Label == "搜索")
        {
            _ = ShowSearch(render, catalog, location.Key);
        }
        else if (location.Label == "收藏")
        {
            ShowFavorites();
        }
        else if (location.Label == "最近播放")
        {
            ShowRecent();
        }
        else if (location.Label == "课程")
        {
            ShowCourse(location.Key);
        }
    }

    async Task ShowSearch(int render, Catalog current, string query)
    {
        var (results, fallback) = await Task.Run(() =>
        {
            var found = current.Search(query, out var prefix);
            return (found, prefix);
        });
        if (closed || render != renderNumber || location.Label != "搜索" || location.Key != query) return;
        if (fallback.Length > 0) page.Children.Add(Text($"已显示“{fallback}”的结果", 14));
        CourseList(results, "未找到相关内容");
    }

    void CourseList(IEnumerable<Course> courses, string empty = "暂无课程")
    {
        var cards = courses.DistinctBy(course => course.Id).Select(course => CourseCard(course, CourseStatus(course), 308)).ToArray();
        if (cards.Length == 0) page.Children.Add(Text(empty, 15));
        else page.Children.Add(CardGrid(cards));
    }

    void Shelf(string heading, IEnumerable<(Course Course, string Note)> entries, Action? browse = null)
    {
        var cards = new StackPanel { Orientation = Orientation.Horizontal, Spacing = DesktopSize("shelfCardGap") };
        bool recent = heading == "新课程";
        bool featured = heading == "编辑精选";
        var standard = DesktopSize(recent ? "shelfLargeCard" : "shelfSmallCard");
        foreach (var (course, note) in entries.DistinctBy(entry => entry.Course.Id))
        {
            var label = featured && note.Length > 0 ? note : course.Title;
            var subtitle = recent && note.Length > 0 ? "更新至 " + note : "";
            cards.Children.Add(CourseCard(course, subtitle, (int)standard, label));
        }
        if (cards.Children.Count == 0) return;

        var group = new StackPanel { Spacing = DesktopSize("shelfTitleGap"), Margin = new Thickness(0, 0, 0, DesktopSize("shelfGap")) };
        var title = Text(heading, DesktopSize("shelfTitleFont"), FontWeights.SemiBold);
        title.VerticalAlignment = VerticalAlignment.Center;
        var scroller = new ScrollViewer
        {
            Content = cards,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            HorizontalScrollMode = ScrollMode.Enabled,
            VerticalScrollMode = ScrollMode.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };

        var previous = MakeButton(Icon("chevron-back", 12), heading + "，向左浏览",
            () => scroller.ChangeView(scroller.HorizontalOffset - scroller.ViewportWidth, null, null));
        var next = MakeButton(Icon("chevron-forward", 12), heading + "，向右浏览",
            () => scroller.ChangeView(scroller.HorizontalOffset + scroller.ViewportWidth, null, null));
        ClearButtonChrome(previous);
        ClearButtonChrome(next);
        previous.Width = next.Width = 28;
        previous.Height = next.Height = 24;
        previous.MinWidth = next.MinWidth = 0;
        previous.MinHeight = next.MinHeight = 0;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Number("space", "textGap") };
        buttons.Children.Add(previous);
        buttons.Children.Add(next);
        var groupHeader = new Grid();
        groupHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        groupHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (browse is null) groupHeader.Children.Add(title);
        else
        {
            var link = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            link.Children.Add(title);
            link.Children.Add(Icon("chevron-forward", 14));
            var headingButton = MakeButton(link, heading, browse);
            ClearButtonChrome(headingButton);
            groupHeader.Children.Add(headingButton);
        }
        Grid.SetColumn(buttons, 1);
        groupHeader.Children.Add(buttons);

        bool hovering = false;
        void UpdateScrollButtons()
        {
            buttons.Visibility = scroller.ScrollableWidth > 1 ? Visibility.Visible : Visibility.Collapsed;
            previous.IsEnabled = scroller.HorizontalOffset > 1;
            next.IsEnabled = scroller.HorizontalOffset + 1 < scroller.ScrollableWidth;
            buttons.Opacity = hovering || ContainsKeyboardFocus(group) ? 1 : 0;
        }
        group.PointerEntered += (_, _) => { hovering = true; UpdateScrollButtons(); };
        group.PointerExited += (_, _) => { hovering = false; UpdateScrollButtons(); };
        group.GotFocus += (_, _) => UpdateScrollButtons();
        group.LostFocus += (_, _) => UpdateScrollButtons();
        scroller.SizeChanged += (_, _) =>
        {
            double scale = shell.ActualWidth >= DesktopSize("shelfFullWidth") ? 1 :
                Math.Clamp(viewport.ActualWidth / DesktopSize("shelfScaleWidth"), DesktopSize("shelfMinimumScale"), 1);
            double width = Math.Round(standard * scale);
            foreach (Button card in cards.Children)
            {
                var label = (StackPanel)card.Content;
                label.Width = width;
                var art = (Border)label.Children[0];
                art.Width = width;
                art.Height = width * 9 / 16;
            }
            UpdateScrollButtons();
        };
        scroller.ViewChanged += (_, _) => UpdateScrollButtons();
        group.Children.Add(groupHeader);
        group.Children.Add(scroller);
        page.Children.Add(group);
    }

    static bool ContainsKeyboardFocus(FrameworkElement root)
    {
        if (root.XamlRoot is not { } xamlRoot || FocusManager.GetFocusedElement(xamlRoot) is not FrameworkElement { FocusState: FocusState.Keyboard } focused)
            return false;
        for (DependencyObject? item = focused; item is not null; item = VisualTreeHelper.GetParent(item))
            if (ReferenceEquals(item, root)) return true;
        return false;
    }

    Button CourseCard(Course course, string detail, int width, string? displayTitle = null)
    {
        var label = new StackPanel { Width = width };
        label.Children.Add(Artwork(course, width));
        var title = Text(displayTitle ?? course.Title, 14);
        title.Margin = new Thickness(0, Number("space", "cardImageToTitle"), 0, 0);
        title.MaxLines = 2;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        label.Children.Add(title);
        if (detail.Length > 0)
        {
            var subtitle = Text(detail, Number("font", "style", "caption", "size"));
            subtitle.Margin = new Thickness(0, Number("space", "textGap"), 0, 0);
            subtitle.Foreground = Color("labelSecondary");
            subtitle.MaxLines = 1;
            subtitle.TextTrimming = TextTrimming.CharacterEllipsis;
            label.Children.Add(subtitle);
        }
        string name = displayTitle ?? course.Title;
        var button = MakeButton(label, detail.Length > 0 ? $"{name}，{detail}" : name, () => OpenCourseCard(course.Id));
        ClearHoverChrome(button);
        button.VerticalAlignment = VerticalAlignment.Top;
        return button;
    }

    static void ClearButtonChrome(Button button)
    {
        button.Padding = new Thickness(0);
        button.BorderThickness = new Thickness(0);
        button.Background = new SolidColorBrush(Colors.Transparent);
    }

    static void ClearHoverChrome(Button button)
    {
        ClearButtonChrome(button);
        foreach (var key in new[] { "ButtonBackgroundPointerOver", "ButtonBackgroundPressed",
            "ButtonBorderBrushPointerOver", "ButtonBorderBrushPressed" })
            button.Resources[key] = new SolidColorBrush(Colors.Transparent);
    }

    static Viewbox Moon(bool active) => Icon(active ? "moon" : "moon-outline");

    static Viewbox Icon(string name, double size = 18, bool accent = false, Brush? foreground = null)
    {
        var collection = Icons.GetProperty("icons");
        if (!collection.TryGetProperty(name, out var icon)) icon = collection.GetProperty("book-outline");
        var drawing = new Grid { Width = 24, Height = 24 };
        foreach (var item in icon.EnumerateArray())
            drawing.Children.Add(Shape(item.GetProperty("d").GetString()!, item.TryGetProperty("fill", out var fill) && fill.GetBoolean(),
                item.TryGetProperty("w", out var width) ? width.GetDouble() : Icons.GetProperty("defaultStroke").GetDouble(), accent, foreground));
        return new Viewbox { Width = size, Height = size, Child = drawing, IsHitTestVisible = false };
    }

    static Viewbox StrokeIcon(string data, double size = 18, bool accent = false)
    {
        var drawing = new Grid { Width = 24, Height = 24 };
        drawing.Children.Add(Shape(data, false, 1.65, accent));
        return new Viewbox { Width = size, Height = size, Child = drawing, IsHitTestVisible = false };
    }

    static Viewbox LessonIcon(bool completed)
    {
        const string lesson = "M5,10 V5 Q5,3.5 6.5,3.5 H20 Q21.5,3.5 21.5,5 V16 Q21.5,18 20,18 H11";
        var drawing = new Grid { Width = 24, Height = 24 };
        drawing.Children.Add(Shape(lesson, false, 1.65));
        drawing.Children.Add(Shape("F0 " + LessonBadge(completed), true, 0));
        return new Viewbox { Width = 18, Height = 18, Child = drawing, IsHitTestVisible = false };
    }

    static PathIcon LessonMenuIcon(bool completed)
    {
        // MenuFlyoutItem uses a filled PathIcon, so the lesson outline is a closed path.
        const string xml = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        const string outline = "M4.2,10 V5 Q4.2,2.7 6.5,2.7 H20 Q22.3,2.7 22.3,5 V16 Q22.3,18.8 20,18.8 H11 Q10.2,18.8 10.2,18 Q10.2,17.2 11,17.2 H20 Q20.7,17.2 20.7,16 V5 Q20.7,4.3 20,4.3 H6.5 Q5.8,4.3 5.8,5 V10 Q5.8,10.8 5,10.8 Q4.2,10.8 4.2,10 Z";
        return (PathIcon)XamlReader.Load($"<PathIcon xmlns=\"{xml}\" Data=\"F0 {outline}{LessonBadge(completed)}\" />");
    }

    static string LessonBadge(bool completed) => " M5.5,12 A4.5,4.5 0 1 1 5.49,12 Z " +
        (completed ? "M2.9,15.8 H8.1 V17.2 H2.9 Z" : "M2.6,16.4 L3.5,15.5 L5,17 L7.6,14.2 L8.5,15.1 L5,18.8 Z");

    static Microsoft.UI.Xaml.Shapes.Path Shape(string data, bool filled, double width, bool accent = false, Brush? foreground = null)
    {
        const string xml = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var path = (Microsoft.UI.Xaml.Shapes.Path)XamlReader.Load($"<Path xmlns=\"{xml}\" Data=\"{data}\" />");
        var color = foreground ?? (accent ? ThemeBrush("AccentTextFillColorPrimaryBrush", "appNoticeLink") :
            ThemeBrush("TextFillColorPrimaryBrush", "labelPrimary"));
        if (filled) path.Fill = color;
        else
        {
            path.Stroke = color;
            path.StrokeThickness = width;
            path.StrokeStartLineCap = path.StrokeEndLineCap = PenLineCap.Round;
        }
        return path;
    }

    static TextBlock Text(string value, double size, Windows.UI.Text.FontWeight? weight = null) => new()
    {
        Text = value, FontSize = size, FontWeight = weight ?? FontWeights.Normal, TextWrapping = TextWrapping.Wrap,
    };

    static Button MakeButton(object content, string label, Action action)
    {
        var button = new Button();
        Configure(button, content, label, action);
        return button;
    }

    static void Configure(Button button, object content, string label, Action action)
    {
        button.Content = content;
        AutomationProperties.SetName(button, label);
        button.Click += (_, _) => action();
    }

    static JsonElement ReadDesign() => ReadJson("design.json");

    static JsonElement ReadJson(string name)
    {
        using var file = typeof(MainWindow).Assembly.GetManifestResourceStream(name)!;
        using var json = JsonDocument.Parse(file);
        return json.RootElement.Clone();
    }

    static double Number(params string[] path)
    {
        var value = Design;
        foreach (var key in path) value = value.GetProperty(key);
        return value.GetDouble();
    }

    static SolidColorBrush Color(string key)
    {
        var contrast = new Windows.UI.ViewManagement.AccessibilitySettings();
        if (contrast.HighContrast && Application.Current.Resources.TryGetValue(key switch
        {
            "appNoticeLink" => "SystemColorHotlightColor",
            "appNoticeBackground" or "background" or "backgroundSecondary" => "SystemColorWindowColor",
            _ => "SystemColorWindowTextColor",
        }, out var systemColor) && systemColor is Windows.UI.Color accessible)
            return new SolidColorBrush(accessible);
        return Hex(Design.GetProperty("color").GetProperty(key).GetProperty("light").GetString()!);
    }

    static SolidColorBrush Hex(string hex)
    {
        var value = hex.TrimStart('#');
        return new SolidColorBrush(Windows.UI.Color.FromArgb(255, byte.Parse(value[..2], NumberStyles.HexNumber),
            byte.Parse(value[2..4], NumberStyles.HexNumber), byte.Parse(value[4..6], NumberStyles.HexNumber)));
    }
}
