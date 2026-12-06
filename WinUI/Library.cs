using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Microsoft.UI;

namespace Zhibei.Desktop;

internal sealed partial class MainWindow
{
    static string CourseStatus(Course course) => course.Status == "completed" ? "已完结" : "更新中";

    static ItemsRepeater CardGrid(Button[] cards, double minimum = 220, double maximum = 308, double gap = 20)
    {
        var layout = new UniformGridLayout
        {
            MinItemWidth = minimum,
            MinColumnSpacing = gap,
            MinRowSpacing = gap,
        };
        var grid = new ItemsRepeater { ItemsSource = cards, Layout = layout };
        grid.SizeChanged += (_, args) =>
        {
            double available = args.NewSize.Width;
            if (available <= 0) return;
            int count = Math.Max(1, (int)((available + gap) / (minimum + gap)));
            double width = Math.Max(1, Math.Min(maximum, Math.Floor((available - (count - 1) * gap) / count)));
            layout.MinItemWidth = width;
            foreach (var card in cards)
            {
                card.Width = width;
                if (card.Content is StackPanel { Children: var children } && children[0] is Border art)
                {
                    var label = (StackPanel)card.Content;
                    label.Width = width;
                    art.Width = width;
                    art.Height = width * 9 / 16;
                }
            }
        };
        return grid;
    }

    void ShowCategories()
    {
        string[] names = ["orange", "blue", "purple", "pink", "teal", "olive", "green", "brown",
            "red", "amber", "magenta", "indigo", "slate", "forest", "cocoa", "cyan", "wine", "charcoal"];
        string[] randomIcons = ["school-outline", "shield-checkmark-outline", "planet-outline", "infinite-outline",
            "bulb-outline", "flower-outline", "book-outline", "leaf-outline", "accessibility-outline", "flame-outline",
            "library-outline", "chatbubble-ellipses-outline", "sunny-outline", "moon-outline", "star-outline", "heart-outline",
            "cloudy-outline", "water-outline"];
        var palette = Design.GetProperty("contentPalette");
        var colors = palette.GetProperty("colors").EnumerateArray().Concat(palette.GetProperty("categoryExtraColors").EnumerateArray())
            .Select(value => Hex(value.GetString()!)).ToArray();
        var highContrast = new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast;
        var buttons = catalog.Categories
            .OrderBy(category => catalog.CategoryOrder.IndexOf(category.Id) is var index && index >= 0 ? index : int.MaxValue)
            .Select(category =>
        {
            var foreground = highContrast ? ThemeBrush("TextFillColorPrimaryBrush", "labelPrimary") : new SolidColorBrush(Colors.White);
            var title = Text(category.Name, 17, FontWeights.SemiBold);
            title.Foreground = foreground;
            title.VerticalAlignment = VerticalAlignment.Bottom;
            var icon = Icon(category.Icon == "random" ? randomIcons[CategoryHash(category.Id, 0x5a) % randomIcons.Length] : category.Icon, 26,
                foreground: foreground);
            icon.HorizontalAlignment = HorizontalAlignment.Right;
            icon.VerticalAlignment = VerticalAlignment.Top;
            icon.Opacity = .6;
            var label = new Grid();
            label.Children.Add(icon);
            label.Children.Add(title);
            var button = MakeButton(label, category.Name, () => Go(new("分类详情", category.Id)));
            ClearHoverChrome(button);
            button.Padding = new Thickness(14);
            button.Height = 96;
            button.MinWidth = 0;
            button.CornerRadius = new CornerRadius(Number("radius", "tile"));
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.VerticalContentAlignment = VerticalAlignment.Stretch;
            int colorIndex = Array.IndexOf(names, category.Color);
            if (!highContrast)
            {
                button.Background = colors[colorIndex < 0 ? (int)(CategoryHash(category.Id) % 8) : colorIndex];
                button.Resources["ButtonBackgroundPointerOver"] = button.Background;
                button.Resources["ButtonBackgroundPressed"] = button.Background;
            }
            return button;
        }).ToArray();
        page.Children.Add(CardGrid(buttons, 180, 280, 12));
    }

    static uint CategoryHash(string id, uint salt = 0)
    {
        uint hash = 2166136261 ^ salt;
        foreach (char character in id) hash = unchecked((hash ^ character) * 16777619);
        return hash;
    }

    void ShowFavorites()
    {
        var saved = store.Favorites();
        if (saved.Count == 0) { page.Children.Add(Text("暂无收藏", 15)); return; }
        page.Children.Add(Text($"{saved.Count} 门课", 14));
        var cards = saved.Select(item =>
        {
            var course = FindCourse(item.Id);
            var card = CourseCard(course ?? new Course(item.Id, item.Title, "", item.Cover, "", "", 0, []),
                course is null ? "已下架" : CourseStatus(course), 308);
            var menu = new MenuFlyout();
            AddMenuAction(menu, "取消收藏", () => { store.RemoveFavorite(item.Id); Render(); }, "bookmark-outline");
            card.ContextFlyout = menu;
            return card;
        }).ToArray();
        page.Children.Add(CardGrid(cards));
    }

    void ShowRecent()
    {
        var recent = store.Recent();
        clearRecentButton.IsEnabled = recent.Count > 0;
        if (recent.Count == 0) { page.Children.Add(Text("暂无收听记录", 15)); return; }
        page.Children.Add(Text($"{recent.Count} 条记录", 14));
        var rows = new StackPanel { MaxWidth = DesktopSize("courseMaxWidth") };
        page.Children.Add(rows);
        foreach (var item in recent)
        {
            var course = FindCourse(item.CourseId);
            var episode = course?.Episodes.Find(entry => entry.Id == item.Id);
            var row = Row();
            row.ColumnSpacing = 8;
            var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            foreach (var title in new[] { course?.Title ?? item.CourseTitle, item.Title })
            {
                var text = Text(title, 14);
                text.TextWrapping = TextWrapping.NoWrap;
                text.TextTrimming = TextTrimming.CharacterEllipsis;
                if (label.Children.Count > 0) text.Foreground = Color("labelSecondary");
                label.Children.Add(text);
            }
            var pill = new CoursePill(recent: true);
            pill.View.VerticalAlignment = VerticalAlignment.Center;
            pill.SetProgress(item.Progress, episode?.Duration ?? 0);
            if (episode is null) pill.Duration.Text = "已下架";
            var entry = new Grid { ColumnSpacing = 12 };
            entry.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            entry.ColumnDefinitions.Add(new ColumnDefinition { Width = Flexible });
            entry.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var artCourse = course ?? new Course(item.CourseId, item.CourseTitle, "", item.Cover, "", "", 0, []);
            var artwork = Artwork(artCourse, 96);
            artwork.CornerRadius = new CornerRadius(6);
            entry.Children.Add(artwork);
            Grid.SetColumn(label, 1);
            entry.Children.Add(label);
            Grid.SetColumn(pill.View, 2);
            entry.Children.Add(pill.View);
            var play = RowButton(entry, item.Title, () =>
            {
                if (course is not null && episode is not null) player.Select(course, episode, false);
                else _ = ShowPlaybackMessage(course is null ? "这门课已下架" : "这一集已下架", null);
            });
            ClearHoverChrome(play);
            play.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            play.Padding = new Thickness(0);
            var menu = new MenuFlyout();
            if (course is not null && episode is not null)
            {
                var mark = new MenuFlyoutItem();
                menu.Opening += (_, _) =>
                {
                    bool completed = store.ReadProgress(episode.Id)?.Completed == true;
                    mark.Text = completed ? "标记为未听完" : "标记为已听完";
                    mark.Icon = LessonMenuIcon(completed);
                };
                mark.Click += (_, _) => player.Mark(course, episode, store.ReadProgress(episode.Id)?.Completed != true);
                menu.Items.Add(mark);
                courseRows[episode.Id] = new(pill);
            }
            AddMenuAction(menu, "前往课程", () => Go(new("课程", item.CourseId)), "arrow-forward-circle-outline");
            play.ContextFlyout = menu;
            row.Children.Add(play);
            var details = MakeButton(Icon("arrow-forward-circle-outline"), "前往课程", () => Go(new("课程", item.CourseId)));
            ClearButtonChrome(details);
            Grid.SetColumn(details, 1);
            row.Children.Add(details);
            rows.Children.Add(new Border
            {
                Child = row, Padding = new Thickness(0, 10, 0, 10), BorderThickness = new Thickness(0, 0, 0, 1),
                BorderBrush = ThemeBrush("CardStrokeColorDefaultBrush", "separator"),
            });
        }
    }

    async Task ClearRecent()
    {
        if (await Confirm("清空最近列表？", "列表中的记录会被移除。各课程的收听进度、已听完标记不受影响。", "清空"))
        {
            store.ClearRecent();
            Render();
        }
    }

    async Task<bool> Confirm(string title, string message, string? action, string close = "取消")
    {
        if (confirmationOpen || updateDialogOpen || closed) return false;
        confirmationOpen = true;
        try
        {
            var dialog = new ContentDialog
            {
                XamlRoot = shell.XamlRoot, Title = title, Content = message,
                PrimaryButtonText = action ?? "", CloseButtonText = close,
            };
            return await dialog.ShowAsync() == ContentDialogResult.Primary && !closed;
        }
        finally { confirmationOpen = false; }
    }

    async Task ShowPlaybackMessage(string message, Episode? retry)
    {
        if (await Confirm("播放提示", message, retry is null ? null : "重试", "关闭") && player.Episode == retry)
            player.Toggle();
    }

    static Grid Row()
    {
        var row = new Grid { ColumnSpacing = Number("space", "cardGap") };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        return row;
    }

    static Button RowButton(object content, string label, Action onClick)
    {
        var button = MakeButton(content, label, onClick);
        ClearButtonChrome(button);
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.HorizontalContentAlignment = HorizontalAlignment.Left;
        button.Padding = new Thickness(8, 6, 8, 6);
        return button;
    }

    static MenuFlyoutItem AddMenuAction(MenuFlyout menu, string label, Action onClick, string? icon = null)
    {
        var item = new MenuFlyoutItem { Text = label };
        if (icon is not null) item.Icon = new SymbolIcon(icon == "arrow-forward-circle-outline" ? Symbol.Forward : Symbol.Favorite);
        item.Click += (_, _) => onClick();
        menu.Items.Add(item);
        return item;
    }

    void UpdateSpectrum()
    {
        SpectrumBars? next = null;
        if (player.Playing && player.Episode is { } episode && courseRows.TryGetValue(episode.Id, out var row))
            next = row.Pill.Spectrum;
        if (ReferenceEquals(activeSpectrum, next)) return;
        if (activeSpectrum is not null) activeSpectrum.Opacity = 0;
        activeSpectrum = next;
        if (next is not null)
        {
            next.Opacity = 1;
            next.SetLevels([]);
        }
        spectrum.SetActive(next is not null);
    }

    sealed class SpectrumBars : StackPanel
    {
        readonly Rectangle[] bars;
        readonly double width = Number("component", "audioWaveform", "barWidth");
        readonly double height = Number("component", "audioWaveform", "height");

        public SpectrumBars()
        {
            Orientation = Orientation.Horizontal;
            Spacing = Number("component", "audioWaveform", "spacing");
            Width = Number("component", "audioWaveform", "width");
            Height = height;
            Opacity = 0;
            VerticalAlignment = VerticalAlignment.Center;
            bars = new Rectangle[4];
            for (int index = 0; index < bars.Length; index++)
            {
                var bar = new Rectangle
                {
                    Width = width, Height = width, RadiusX = width / 2, RadiusY = width / 2,
                    Fill = Color("labelPrimary"), VerticalAlignment = VerticalAlignment.Center,
                };
                bars[index] = bar;
                Children.Add(bar);
            }
        }

        public void SetLevels(double[] levels)
        {
            for (int index = 0; index < bars.Length; index++)
                bars[index].Height = index < levels.Length ? width + (height - width) * levels[index] : width;
        }
    }
}
