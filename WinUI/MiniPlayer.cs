using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;

namespace Zhibei.Desktop;

internal sealed partial class MainWindow
{
    readonly Grid playerInfo = new();
    readonly StackPanel trackText = new();
    readonly Grid seekTimes = new();
    readonly Grid seekRail = new() { IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center };
    readonly Border seekFill = new() { HorizontalAlignment = HorizontalAlignment.Left };
    readonly HashSet<UIElement> seekHover = [];
    readonly Border seekFocus = new();
    bool hoveringSeek;
    uint? scrubbingPointer;
    string? scrubEpisode;

    static double MiniSize(string key) => Number("component", "windowsMiniPlayer", key);

    void BuildPlayer()
    {
        playerBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        playerBar.ColumnDefinitions.Add(new ColumnDefinition { Width = Flexible });
        playerBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        Configure(rewind, SkipIcon(15, false), "后退 15 秒", () => player.Seek(player.Position - Number("player", "seekBackSeconds")));
        Configure(toggle, Icon("play", 20), "播放", player.Toggle);
        Configure(forward, SkipIcon(30, true), "前进 30 秒", () => player.Seek(player.Position + Number("player", "seekForwardSeconds")));
        Configure(rate, "1×", "播放倍速", () => { });
        rate.FontSize = 15;
        var rates = Design.GetProperty("ratePicker").GetProperty("rates").EnumerateArray().Select(option => option.GetDouble());
        rate.Flyout = ChoiceMenu(rates, () => player.Rate, value => value == 1 ? "1×（正常）" : $"{value:0.##}×", player.SetRate);

        Configure(sleep, Moon(false), "睡眠定时", () => { });
        sleep.Flyout = ChoiceMenu(new[] { -1, 60, 45, 30, 15, 10, 5, 0 }, () => player.Sleep,
            value => value switch { -1 => "单集结束时", 0 => "关闭", 60 => "1 小时", _ => $"{value} 分钟" }, player.SetSleep);

        var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var button in new[] { rate, rewind, toggle, forward, sleep })
        {
            StylePlayerButton(button);
            controls.Children.Add(button);
        }
        toggle.Background = ThemeBrush("SubtleFillColorSecondaryBrush", "backgroundSecondary");
        playerBar.Children.Add(controls);

        BuildPlayerInfo();
        Grid.SetColumn(playerInfo, 1);
        playerBar.Children.Add(playerInfo);

        Configure(more, Icon("ellipsis-horizontal"), "更多播放选项", () => { });
        StylePlayerButton(more);
        var menu = new MenuFlyout { Placement = FlyoutPlacementMode.Top };
        menu.Opening += (_, _) =>
        {
            menu.Items.Clear();
            if (player.Course is not { } course || player.Episode is not { } episode) return;
            bool completed = store.ReadProgress(episode.Id)?.Completed == true;
            bool favorite = store.IsFavorite(course.Id);
            AddMenuAction(menu, completed ? "标记为未听完" : "标记为已听完", () => player.Mark(course, episode, !completed))
                .Icon = LessonMenuIcon(completed);
            AddMenuAction(menu, favorite ? "取消收藏课程" : "收藏课程", () =>
            {
                store.Favorite(course, !favorite);
                Render();
            }, "bookmark-outline");
            AddMenuAction(menu, "前往课程", () => Go(new("课程", course.Id)), "arrow-forward-circle-outline");
        };
        more.Flyout = menu;
        Grid.SetColumn(more, 2);
        playerBar.Children.Add(more);

        var shadow = new ThemeShadow();
        shadow.Receivers.Add(browseLayer);
        var fallback = ThemeBrush("SolidBackgroundFillColorBaseBrush", "backgroundSecondary");
        var tint = fallback is SolidColorBrush fill ? fill.Color : Color("backgroundSecondary").Color;
        playerFrame = new Border
        {
            Visibility = Visibility.Collapsed,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(16, 0, 16, 12),
            MaxWidth = MiniSize("width"),
            CornerRadius = new CornerRadius(MiniSize("glassRadius")),
            Background = new AcrylicBrush { TintColor = tint, TintOpacity = MiniSize("glassTintOpacity"), FallbackColor = tint },
            BorderBrush = ThemeBrush("CardStrokeColorDefaultBrush", "separator"),
            BorderThickness = new Thickness(1),
            Shadow = shadow,
            Translation = new System.Numerics.Vector3(0, 0, (float)MiniSize("glassBlur")),
            Child = playerBar,
        };
        Grid.SetRow(playerFrame, 1);
        contentArea.Children.Add(playerFrame);
        playerFrame.SizeChanged += (_, e) =>
        {
            if (e.NewSize.Width > 0) ResizePlayer(controls, e.NewSize.Width);
            UpdateBottomInset();
        };
        ResizePlayer(controls, MiniSize("width"));
    }

    static MenuFlyout ChoiceMenu<T>(IEnumerable<T> options, Func<T> getCurrent, Func<T, string> label, Action<T> apply)
    {
        var menu = new MenuFlyout { Placement = FlyoutPlacementMode.Top };
        foreach (var option in options)
        {
            var item = new ToggleMenuFlyoutItem { Text = label(option) };
            item.Click += (_, _) => apply(option);
            menu.Opening += (_, _) => item.IsChecked = EqualityComparer<T>.Default.Equals(option, getCurrent());
            menu.Items.Add(item);
        }
        return menu;
    }

    void BuildPlayerInfo()
    {
        playerInfo.Height = MiniSize("height");
        playerInfo.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        playerInfo.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        playerInfo.ColumnDefinitions.Add(new ColumnDefinition { Width = Flexible });
        playerInfo.RowDefinitions.Add(new RowDefinition { Height = Flexible });
        playerInfo.RowDefinitions.Add(new RowDefinition { Height = new GridLength(MiniSize("seekAreaHeight")) });

        var metadata = MakeButton("", "前往正在播放的课程", () =>
        {
            if (player.Course is { } course) Go(new("课程", course.Id));
        });
        StylePlayerButton(metadata);
        metadata.HorizontalAlignment = HorizontalAlignment.Stretch;
        metadata.VerticalAlignment = VerticalAlignment.Stretch;
        Grid.SetColumnSpan(metadata, 2);
        Grid.SetRowSpan(metadata, 2);
        playerInfo.Children.Add(metadata);

        trackCover.VerticalAlignment = VerticalAlignment.Center;
        trackCover.Margin = new Thickness(0, 0, MiniSize("artworkGap"), 0);
        trackCover.IsHitTestVisible = false;
        Grid.SetRowSpan(trackCover, 2);
        playerInfo.Children.Add(trackCover);
        playerInfo.SizeChanged += (_, e) => trackCover.Visibility = e.NewSize.Width >=
            MiniSize("artworkWidth") + MiniSize("artworkGap") + MiniSize("artworkMinTextWidth") ? Visibility.Visible : Visibility.Collapsed;

        trackTitle.TextTrimming = trackCourse.TextTrimming = TextTrimming.CharacterEllipsis;
        trackTitle.TextWrapping = trackCourse.TextWrapping = TextWrapping.NoWrap;
        trackCourse.Foreground = ThemeBrush("TextFillColorSecondaryBrush", "labelSecondary");
        trackText.VerticalAlignment = VerticalAlignment.Bottom;
        trackText.IsHitTestVisible = false;
        trackText.Children.Add(trackTitle);
        trackText.Children.Add(trackCourse);
        Grid.SetColumn(trackText, 1);
        playerInfo.Children.Add(trackText);

        seekTimes.ColumnDefinitions.Add(new ColumnDefinition { Width = Flexible });
        seekTimes.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        seekTimes.VerticalAlignment = VerticalAlignment.Bottom;
        seekTimes.Margin = new Thickness(0, 0, 0, 1);
        seekTimes.IsHitTestVisible = false;
        elapsed.Foreground = remaining.Foreground = trackCourse.Foreground;
        seekTimes.Children.Add(elapsed);
        Grid.SetColumn(remaining, 1);
        seekTimes.Children.Add(remaining);
        seekTimes.Opacity = 0;
        Grid.SetColumn(seekTimes, 1);
        playerInfo.Children.Add(seekTimes);

        seekRail.Height = MiniSize("activeTrackHeight");
        seekRail.CenterPoint = new(0, (float)seekRail.Height / 2, 0);
        seekRail.Scale = SeekScale(false);
        if (new Windows.UI.ViewManagement.UISettings().AnimationsEnabled)
        {
            var duration = TimeSpan.FromMilliseconds(Number("motion", "fadeMs"));
            trackText.OpacityTransition = new ScalarTransition { Duration = duration };
            seekTimes.OpacityTransition = new ScalarTransition { Duration = duration };
            seekRail.ScaleTransition = new Vector3Transition { Duration = duration, Components = Vector3TransitionComponents.Y };
        }
        seekRail.Children.Add(new Border { Background = ThemeBrush("SubtleFillColorTertiaryBrush", "progressTrack"), CornerRadius = new CornerRadius(4) });
        seekFill.Background = ThemeBrush("AccentFillColorDefaultBrush", "progressFill");
        seekFill.CornerRadius = new CornerRadius(4);
        seekRail.Children.Add(seekFill);
        seekRail.SizeChanged += (_, _) => UpdateSeekFill();
        seekFocus.CornerRadius = new CornerRadius(4);
        seekFocus.IsHitTestVisible = false;
        seekFocus.BorderBrush = ThemeBrush("FocusStrokeColorOuterBrush", "labelPrimary");
        var seek = new Grid();
        seek.Children.Add(seekFocus);
        seek.Children.Add(seekRail);
        timeline.Opacity = 0;
        timeline.IsThumbToolTipEnabled = false;
        timeline.SmallChange = 5;
        timeline.LargeChange = 30;
        timeline.MinHeight = 0;
        timeline.VerticalAlignment = VerticalAlignment.Stretch;
        AutomationProperties.SetName(timeline, "播放进度");
        timeline.ValueChanged += (_, args) =>
        {
            UpdateSeekFill();
            if (!settingTimeline && scrubbingPointer is null && player.CanSeek) player.Seek(args.NewValue);
        };
        seek.Children.Add(timeline);
        timeline.IsHitTestVisible = false;
        var scrubSurface = new Border { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
        seek.Children.Add(scrubSurface);
        scrubSurface.PointerEntered += (_, _) => { hoveringSeek = true; ShowSeekTimes(); };
        playerInfo.PointerExited += (_, _) => { hoveringSeek = false; ShowSeekTimes(); };
        scrubSurface.PointerPressed += (_, e) =>
        {
            if (!player.CanSeek || scrubbingPointer is not null || !e.GetCurrentPoint(scrubSurface).Properties.IsLeftButtonPressed ||
                !scrubSurface.CapturePointer(e.Pointer)) return;
            scrubbingPointer = e.Pointer.PointerId;
            scrubEpisode = player.Episode?.Id;
            timeline.Focus(FocusState.Pointer);
            PreviewSeek(scrubSurface, e);
            ShowSeekTimes();
            e.Handled = true;
        };
        scrubSurface.PointerMoved += (_, e) =>
        {
            if (scrubbingPointer == e.Pointer.PointerId) PreviewSeek(scrubSurface, e);
        };
        scrubSurface.PointerReleased += (_, e) =>
        {
            if (scrubbingPointer != e.Pointer.PointerId) return;
            PreviewSeek(scrubSurface, e);
            if (scrubEpisode == player.Episode?.Id) player.Seek(timeline.Value);
            scrubSurface.ReleasePointerCapture(e.Pointer);
            e.Handled = true;
        };
        scrubSurface.PointerCaptureLost += (_, e) =>
        {
            if (scrubbingPointer != e.Pointer.PointerId) return;
            scrubbingPointer = null;
            scrubEpisode = null;
            var position = e.GetCurrentPoint(playerInfo).Position;
            if (position.X < 0 || position.Y < 0 || position.X >= playerInfo.ActualWidth || position.Y >= playerInfo.ActualHeight)
                hoveringSeek = false;
            UpdatePlayer();
            ShowSeekTimes();
        };
        Grid.SetColumn(seek, 1);
        Grid.SetRow(seek, 1);
        playerInfo.Children.Add(seek);
        foreach (var target in new[] { rewind, forward })
        {
            target.PointerEntered += (_, _) => { seekHover.Add(target); ShowSeekTimes(); };
            target.PointerExited += (_, _) => { seekHover.Remove(target); ShowSeekTimes(); };
        }
        foreach (var target in new Control[] { rewind, forward, timeline })
        {
            target.GotFocus += (_, _) => ShowSeekTimes();
            target.LostFocus += (_, _) => ShowSeekTimes();
        }
    }

    void PreviewSeek(FrameworkElement surface, PointerRoutedEventArgs args)
    {
        if (surface.ActualWidth > 0)
            timeline.Value = Math.Clamp(args.GetCurrentPoint(surface).Position.X / surface.ActualWidth, 0, 1) * timeline.Maximum;
    }

    void ResizePlayer(StackPanel controls, double width)
    {
        bool compact = width < Number("component", "windowsMiniPlayer", "compact", "belowWidth");
        double Sizing(string key) => compact ? Number("component", "windowsMiniPlayer", "compact", key) : MiniSize(key);
        double padding = Sizing("padding");
        playerBar.Padding = new Thickness(padding, MiniSize("verticalPadding"), padding, MiniSize("verticalPadding"));
        controls.Spacing = compact ? 0 : MiniSize("controlSpacing");
        foreach (Button button in controls.Children)
        {
            button.Width = button == rate ? Sizing("rateWidth") : Sizing("controlSize");
            button.Height = Sizing("controlSize");
        }
        more.Width = more.Height = Sizing("controlSize");
        playerInfo.Margin = new Thickness(Sizing("infoLeadingSpace"), 0, Sizing("infoTrailingSpace"), 0);
    }

    void ShowSeekTimes()
    {
        bool sliderFocused = timeline.FocusState == FocusState.Keyboard;
        bool expanded = scrubbingPointer is not null || hoveringSeek || seekHover.Count > 0 || sliderFocused ||
            rewind.FocusState == FocusState.Keyboard || forward.FocusState == FocusState.Keyboard;
        trackText.Opacity = expanded ? 0 : 1;
        seekTimes.Opacity = expanded ? 1 : 0;
        seekRail.Scale = SeekScale(expanded);
        seekFocus.BorderThickness = new Thickness(sliderFocused ? 1 : 0);
    }

    static System.Numerics.Vector3 SeekScale(bool expanded) =>
        new(1, expanded ? 1 : (float)(MiniSize("idleTrackHeight") / MiniSize("activeTrackHeight")), 1);

    void UpdateSeekFill()
    {
        seekFill.Width = seekRail.ActualWidth * (timeline.Maximum > 0 ? Math.Clamp(timeline.Value / timeline.Maximum, 0, 1) : 0);
        elapsed.Text = Progress.Clock(timeline.Value);
        remaining.Text = "−" + Progress.Clock(Math.Max(0, player.Duration - timeline.Value));
    }

    static void StylePlayerButton(Button button)
    {
        ClearHoverChrome(button);
        button.MinWidth = button.MinHeight = 0;
        button.CornerRadius = new CornerRadius(22);
        ToolTipService.SetToolTip(button, AutomationProperties.GetName(button));
    }

    static Grid SkipIcon(int seconds, bool forward)
    {
        var drawing = new Grid { Width = 24, Height = 24 };
        var arrow = Shape("M 4.5,8.6 A 8.5,8.5 0 1 0 12,4.2 M 15.3,1.5 L 12,4.2 L 15.3,7.1", false, 1.6);
        if (forward)
        {
            arrow.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
            arrow.RenderTransform = new ScaleTransform { ScaleX = -1 };
        }
        drawing.Children.Add(arrow);
        var label = Text(seconds.ToString(), 9, FontWeights.SemiBold);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.VerticalAlignment = VerticalAlignment.Center;
        label.Margin = new Thickness(0, 3, 0, 0);
        drawing.Children.Add(label);
        return drawing;
    }

    void UpdatePlayer()
    {
        if (closed) return;
        if (player.Episode == null) { UpdateRows(); return; }
        bool show = playerFrame.Visibility != Visibility.Visible;
        playerFrame.Visibility = Visibility.Visible;
        if (show) UpdateBottomInset();
        trackTitle.Text = player.Error.Length > 0 ? player.Error : player.Episode.Title;
        trackCourse.Text = player.Course?.Title ?? "";
        if (player.Course is { } course && displayedTrackCover != course.Id)
        {
            displayedTrackCover = course.Id;
            var art = Artwork(course, (int)MiniSize("artworkWidth"));
            art.Height = MiniSize("artworkHeight");
            art.CornerRadius = new CornerRadius(6);
            trackCover.Content = art;
        }

        loadingAudio.IsActive = player.Loading;
        var symbol = player.Error.Length > 0 ? "refresh" : player.Playing ? "pause" : "play";
        if (player.Loading)
        {
            if (!ReferenceEquals(toggle.Content, loadingAudio)) toggle.Content = loadingAudio;
        }
        else if (!Equals(toggle.Tag, symbol) || ReferenceEquals(toggle.Content, loadingAudio))
        {
            toggle.Content = Icon(symbol, 20);
            toggle.Tag = symbol;
        }
        AutomationProperties.SetName(toggle, player.Loading || player.Playing ? "暂停" : player.Error.Length > 0 ? "重试播放" : "播放");
        rewind.IsEnabled = forward.IsEnabled = timeline.IsEnabled = player.CanSeek;
        rate.Content = $"{player.Rate:0.##}×";
        bool active = player.Sleep != 0;
        if (sleepOn != active)
        {
            sleepOn = active;
            sleep.Content = Moon(active);
        }
        ToolTipService.SetToolTip(sleep, player.Sleep switch { -1 => "单集结束时", 0 => "睡眠定时：关闭", _ => $"{player.Sleep} 分钟后暂停" });

        if (scrubbingPointer is null)
        {
            settingTimeline = true;
            timeline.Maximum = Math.Max(1, player.Duration);
            timeline.Value = Math.Clamp(player.Position, 0, timeline.Maximum);
            settingTimeline = false;
        }
        UpdateSeekFill();
        UpdateCurrentRow();
    }
}
