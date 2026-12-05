using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Zhibei.Desktop;

internal sealed partial class MainWindow
{
    readonly static GridLength Flexible = new(1, GridUnitType.Star);
    readonly ColumnDefinition sidebarColumn = new();
    readonly Border sidebar = new();
    readonly Grid contentArea = new();
    readonly Grid browseLayer = new();
    readonly ListView sideMenu = new() { SelectionMode = ListViewSelectionMode.Single };
    readonly TextBox searchBox = new() { PlaceholderText = "课程名或拼音首字母", MaxLength = 30 };
    readonly TextBlock headingText = Text("", DesktopSize("headerFont"), FontWeights.SemiBold);
    readonly Button backButton = new();
    readonly Button showSidebar = new();
    readonly Button clearRecentButton = new() { Visibility = Visibility.Collapsed };
    readonly Border startScreen = new() { Visibility = Visibility.Collapsed };
    readonly LoadingSpinner startProgress = new(28);
    readonly TextBlock startTitle = Text("正在准备内容…", 18, FontWeights.SemiBold);
    readonly TextBlock startMessage = Text("第一次使用需要联网，请稍候", 14);
    readonly StackPanel startActions = new() { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
    int startAttempt = 1;
    Location searchReturn = new("主页");
    bool settingSidebar;

    static double DesktopSize(string key) => Number("component", "windowsLayout", key);

    static Brush ThemeBrush(string key, string fallback) =>
        Application.Current.Resources.TryGetValue(key, out var value) && value is Brush brush ? brush : Color(fallback);

    void BuildShell()
    {
        shell.Background = ThemeBrush("SolidBackgroundFillColorBaseBrush", "backgroundSecondary");
        shell.ColumnDefinitions.Add(sidebarColumn);
        shell.ColumnDefinitions.Add(new ColumnDefinition { Width = Flexible });
        shell.Children.Add(sidebar);
        sidebar.BorderThickness = new Thickness(0, 0, 1, 0);
        sidebar.BorderBrush = ThemeBrush("CardStrokeColorDefaultBrush", "separator");

        double sidebarPadding = DesktopSize("sidebarPadding");
        sidebar.Padding = new Thickness(sidebarPadding, 0, sidebarPadding, 16);
        var side = new Grid { RowSpacing = 0 };
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        side.RowDefinitions.Add(new RowDefinition { Height = Flexible });
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        sidebar.Child = side;

        var hide = MakeButton(SidebarIcon(), "隐藏侧栏", () => SetSidebarVisible(false));
        ClearButtonChrome(hide);
        hide.Width = hide.Height = 32;
        hide.HorizontalAlignment = HorizontalAlignment.Right;
        hide.Margin = new Thickness(0, 3, 0, 5);
        side.Children.Add(hide);

        var search = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        var textColor = ThemeBrush("TextFillColorPrimaryBrush", "labelPrimary");
        searchBox.Padding = new Thickness(28, 5, 8, 5);
        searchBox.MinHeight = 32;
        searchBox.Foreground = textColor;
        AutomationProperties.SetName(searchBox, "搜索课程名或拼音");
        search.Children.Add(searchBox);
        var magnifier = Icon("search-outline", 15);
        magnifier.HorizontalAlignment = HorizontalAlignment.Left;
        magnifier.VerticalAlignment = VerticalAlignment.Center;
        magnifier.Margin = new Thickness(8, 0, 0, 0);
        search.Children.Add(magnifier);
        Grid.SetRow(search, 1);
        side.Children.Add(search);

        sideMenu.Background = null;
        sideMenu.BorderThickness = new Thickness(0);
        sideMenu.IsItemClickEnabled = true;
        AutomationProperties.SetName(sideMenu, "导航");
        var itemStyle = new Style(typeof(ListViewItem));
        itemStyle.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 32d));
        itemStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10, 4, 8, 4)));
        itemStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        sideMenu.ItemContainerStyle = itemStyle;
        AddNav("主页", Icon("home-outline", 16, accent: true));
        AddNav("分类", StrokeIcon("M3,3.5 H10 V10.5 H3 Z M14,3.5 H21 V10.5 H14 Z M3,14 H10 V21 H3 Z M14,14 H21 V21 H14 Z", 16, accent: true));
        var library = Text("资料库", 12, FontWeights.SemiBold);
        library.Foreground = textColor;
        library.Margin = new Thickness(0, 12, 0, 0);
        sideMenu.Items.Add(new ListViewItem { Content = library, IsEnabled = false, IsTabStop = false });
        AddNav("最近播放", StrokeIcon("M12,2.8 A9.2,9.2 0 1 1 11.99,2.8 Z M12,6.2 V12 L16,14.4", 16, accent: true));
        AddNav("收藏", Icon("bookmark-outline", 16, accent: true));
        sideMenu.ItemClick += (_, e) => OpenSection(e.ClickedItem);
        sideMenu.SelectionChanged += (_, _) => OpenSection(sideMenu.SelectedItem);
        Grid.SetRow(sideMenu, 2);
        side.Children.Add(sideMenu);

        var about = MakeButton(SideLabel("关于", Icon("information-circle-outline", 16)), "关于智悲佛网", ShowAbout);
        ClearButtonChrome(about);
        about.HorizontalAlignment = HorizontalAlignment.Stretch;
        about.HorizontalContentAlignment = HorizontalAlignment.Left;
        about.Padding = new Thickness(10, 6, 0, 6);
        Grid.SetRow(about, 3);
        side.Children.Add(about);

        contentArea.Background = ThemeBrush("LayerFillColorAltBrush", "background");
        contentArea.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        contentArea.RowDefinitions.Add(new RowDefinition { Height = Flexible });
        Grid.SetColumn(contentArea, 1);
        shell.Children.Add(contentArea);

        double inset = DesktopSize("headerInset");
        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        Configure(showSidebar, SidebarIcon(), "显示侧栏", () => SetSidebarVisible(true));
        Configure(backButton, Icon("chevron-back", 16), "返回", Back);
        foreach (var button in new[] { showSidebar, backButton })
        {
            ClearButtonChrome(button);
            button.Width = button.Height = 32;
            toolbar.Children.Add(button);
        }
        headingText.VerticalAlignment = VerticalAlignment.Center;
        headingText.MinHeight = 24;
        headingText.TextWrapping = TextWrapping.NoWrap;
        headingText.TextTrimming = TextTrimming.CharacterEllipsis;
        var headingRow = new Grid
        {
            ColumnSpacing = 8,
            Padding = new Thickness(inset, 3, inset, 3),
        };
        headingRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headingRow.ColumnDefinitions.Add(new ColumnDefinition { Width = Flexible });
        headingRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headingRow.Children.Add(toolbar);
        Grid.SetColumn(headingText, 1);
        headingRow.Children.Add(headingText);
        Configure(clearRecentButton, Icon("trash-outline", 18, foreground: ThemeBrush("SystemFillColorCriticalBrush", "labelPrimary")),
            "清空最近列表", () => _ = ClearRecent());
        ClearButtonChrome(clearRecentButton);
        clearRecentButton.Width = clearRecentButton.Height = 32;
        ToolTipService.SetToolTip(clearRecentButton, "清空最近列表");
        Grid.SetColumn(clearRecentButton, 2);
        headingRow.Children.Add(clearRecentButton);
        contentArea.Children.Add(new Border
        {
            BorderBrush = ThemeBrush("CardStrokeColorDefaultBrush", "separator"),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = headingRow,
        });

        var browser = browseLayer;
        browser.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        browser.RowDefinitions.Add(new RowDefinition { Height = Flexible });
        double body = DesktopSize("bodyInset");
        double scroll = DesktopSize("scrollInset");
        header.Margin = new Thickness(body, body, body, 0);
        header.Spacing = Number("space", "cardGap");
        browser.Children.Add(header);
        viewport.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        viewport.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        viewport.Content = new Border { Padding = new Thickness(body, body, 2 * scroll, 0), Child = page };
        Grid.SetRow(viewport, 1);
        browser.Children.Add(viewport);
        Grid.SetRow(browser, 1);
        contentArea.Children.Add(browser);
        BuildStartupScreen();
        shell.SizeChanged += (_, _) => ResizeSidebar();
        SetSidebarVisible(true);
        SelectSidebar();

        searchBox.TextChanged += (_, _) => { if (!settingSearch) ReadSearch(); };
    }

    void BuildStartupScreen()
    {
        var body = new StackPanel { Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        startProgress.HorizontalAlignment = HorizontalAlignment.Center;
        startProgress.Margin = new Thickness(0, 0, 0, 8);
        startTitle.TextAlignment = startMessage.TextAlignment = TextAlignment.Center;
        startMessage.Foreground = ThemeBrush("TextFillColorSecondaryBrush", "labelSecondary");
        var retry = MakeButton("重试", "重试", () => _ = Refresh());
        var checkRoute = new Button { Content = "刷新网络线路" };
        AutomationProperties.SetName(checkRoute, "刷新网络线路");
        checkRoute.Click += async (_, _) =>
        {
            checkRoute.Content = "正在检测…";
            checkRoute.IsEnabled = false;
            try { checkRoute.Content = await RefreshRoutes(); }
            finally { checkRoute.IsEnabled = true; }
        };
        startActions.Children.Add(retry);
        startActions.Children.Add(checkRoute);
        body.Children.Add(startProgress);
        body.Children.Add(startTitle);
        body.Children.Add(startMessage);
        body.Children.Add(startActions);
        startScreen.Background = ThemeBrush("SolidBackgroundFillColorBaseBrush", "backgroundSecondary");
        startScreen.Child = body;
        Grid.SetColumnSpan(startScreen, 2);
        shell.Children.Add(startScreen);
    }

    bool UpdateStartupScreen()
    {
        bool visible = catalog.Categories.Count == 0;
        startScreen.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        bool failed = refreshMessage == "暂时无法连接";
        startProgress.IsActive = visible && !failed;
        startProgress.Visibility = failed ? Visibility.Collapsed : Visibility.Visible;
        startActions.Visibility = failed ? Visibility.Visible : Visibility.Collapsed;
        startTitle.Text = failed ? refreshMessage : "正在准备内容…";
        startMessage.Text = failed ? "" : startAttempt > 1
            ? $"第一次使用需要联网，请稍候\n正在重新连接（第 {startAttempt} 次）"
            : "第一次使用需要联网，请稍候";
        startMessage.Visibility = failed ? Visibility.Collapsed : Visibility.Visible;
        return visible;
    }

    void ReadSearch()
    {
        var query = searchBox.Text.Trim();
        if (query == (location.Label == "搜索" ? location.Key : location.Query.Trim())) return;
        searchDelay.Stop();
        if (query.Length == 0)
        {
            if (location.Label == "搜索") Go(searchReturn, false);
            else if (location.Query.Length > 0)
            {
                location = location with { Query = "" };
                if (history.TryPeek(out var previous) && previous.Label == "搜索")
                {
                    history.Pop();
                    history.Push(searchReturn);
                }
            }
            return;
        }
        if (location.Label != "搜索") searchReturn = new(CurrentSection());
        history.Clear();
        location = new("搜索", query, Parent: searchReturn.Label);
        searchDelay.Start();
    }

    void OpenCourseCard(string id) => Go(new("课程", id, Parent: CurrentSection(), Query: searchBox.Text));

    string CurrentSection() => location.Parent.Length > 0 ? location.Parent :
        location.Label is "课程" or "搜索" ? "主页" : location.Label == "分类详情" ? "分类" : location.Label;

    void AddNav(string label, FrameworkElement icon)
    {
        var item = new ListViewItem { Content = SideLabel(label, icon), Tag = label };
        AutomationProperties.SetName(item, label);
        sideMenu.Items.Add(item);
    }

    void OpenSection(object? selected)
    {
        if (settingSidebar || selected is not ListViewItem { Tag: string section }) return;
        history.Clear();
        if (new Location(section) == location) { RenderHeader(); return; }
        Go(new(section), saveHistory: false);
    }

    static StackPanel SideLabel(string label, FrameworkElement icon)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9 };
        icon.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(icon);
        var text = Text(label, 14);
        text.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(text);
        return row;
    }

    static Viewbox SidebarIcon() => StrokeIcon("M4,4.5 H20 Q21.5,4.5 21.5,6 V18 Q21.5,19.5 20,19.5 H4 Q2.5,19.5 2.5,18 V6 Q2.5,4.5 4,4.5 Z M9,5 V19", 18);

    void SetSidebarVisible(bool visible)
    {
        sidebar.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        showSidebar.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
        ResizeSidebar();
    }

    void ResizeSidebar() => sidebarColumn.Width = new GridLength(sidebar.Visibility == Visibility.Visible
        ? Math.Clamp(shell.ActualWidth * DesktopSize("sidebarFraction"), DesktopSize("sidebarMinimum"), DesktopSize("sidebarMaximum")) : 0);

    void SelectSidebar()
    {
        var pages = sideMenu.Items.OfType<ListViewItem>().Where(item => item.Tag is string);
        string Section(Location value) => value.Parent.Length > 0 ? value.Parent : value.Label == "分类详情" ? "分类" : value.Label;
        var selected = new[] { location }.Concat(history).Select(Section)
            .Select(label => pages.FirstOrDefault(item => Equals(item.Tag, label))).FirstOrDefault(item => item is not null);
        settingSidebar = true;
        sideMenu.SelectedItem = selected;
        settingSidebar = false;
    }

    void UpdateBottomInset() => page.Margin = new Thickness(0, 0, 0,
        playerFrame.Visibility == Visibility.Visible ? playerFrame.ActualHeight + playerFrame.Margin.Bottom + 12 : 16);
}
