using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Zhibei.Desktop;

internal sealed partial class MainWindow
{
    sealed record TrackRow(CoursePill Pill, Button? Mark = null);
    string? synopsisCourse;
    bool synopsisExpanded;

    void ShowCourse(string id)
    {
        var course = FindCourse(id);
        if (course is null)
        {
            var empty = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Spacing = 8 };
            empty.Children.Add(Icon("book-outline", 32));
            var name = store.SavedCourseTitle(id);
            empty.Children.Add(Text(name ?? "这门课已下架", 16, FontWeights.SemiBold));
            if (name is not null) empty.Children.Add(Text("已下架", 13));
            if (store.IsFavorite(id))
                empty.Children.Add(MakeButton("取消收藏", "取消收藏", () => { store.RemoveFavorite(id); Render(); }));
            page.Children.Add(empty);
            return;
        }

        if (synopsisCourse != id)
        {
            synopsisCourse = id;
            synopsisExpanded = false;
        }
        int coverWidth = (int)DesktopSize("courseCoverWidth");
        var hero = new Grid { ColumnSpacing = DesktopSize("headerInset") };
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star), MaxWidth = coverWidth });
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        hero.Children.Add(new Viewbox
        {
            Child = Artwork(course, coverWidth),
            Stretch = Microsoft.UI.Xaml.Media.Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            VerticalAlignment = VerticalAlignment.Top,
        });

        var details = new StackPanel { Spacing = 5 };
        details.Children.Add(Text(course.Title, DesktopSize("courseTitleFont"), FontWeights.Bold));

        var summary = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        if (catalog.Categories.Find(item => item.Id == course.Category) is { } category)
        {
            var link = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            link.Children.Add(Text(category.Name, 13));
            link.Children.Add(Icon("chevron-forward", 10));
            var categoryLink = MakeButton(link, category.Name, () => Go(new("分类详情", category.Id)));
            ClearButtonChrome(categoryLink);
            categoryLink.MinHeight = 0;
            summary.Children.Add(categoryLink);
        }
        var status = Text($"· 共 {course.Episodes.Count} 节课 · {CourseStatus(course)}", 13);
        status.Foreground = ThemeBrush("TextFillColorSecondaryBrush", "labelSecondary");
        status.VerticalAlignment = VerticalAlignment.Center;
        summary.Children.Add(status);
        details.Children.Add(summary);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Number("space", "searchBarInset") };
        bool favorite = store.IsFavorite(id);
        actions.Children.Add(CourseAction(favorite ? "已收藏" : "收藏", favorite ? "bookmark" : "bookmark-outline", () =>
        {
            store.Favorite(course, !store.IsFavorite(id));
            Render();
        }));
        actions.Children.Add(CourseAction(location.Reverse ? "从新到旧" : "从旧到新", "swap-vertical", () =>
        {
            location = location with { Reverse = !location.Reverse };
            Render();
        }));
        details.Children.Add(actions);
        if (course.Description.Length > 0)
        {
            var synopsis = Text(course.Description, 14);
            synopsis.Foreground = ThemeBrush("TextFillColorSecondaryBrush", "labelSecondary");
            var expansion = new Expander
            {
                Header = "课程简介",
                IsExpanded = synopsisExpanded,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Content = new ScrollViewer { Content = synopsis, MaxHeight = 104, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            };
            expansion.Expanding += (_, _) => synopsisExpanded = true;
            expansion.Collapsed += (_, _) => synopsisExpanded = false;
            details.Children.Add(expansion);
        }
        Grid.SetColumn(details, 1);
        hero.Children.Add(details);
        page.Children.Add(hero);

        var title = Text("全部课程", DesktopSize("courseListTitleFont"), FontWeights.SemiBold);
        title.Margin = new Thickness(0, DesktopSize("bodyInset"), 0, 4);
        page.Children.Add(title);
        foreach (var episode in location.Reverse ? course.Episodes.AsEnumerable().Reverse() : course.Episodes)
            AddEpisode(course, episode);
        if (course.Episodes.Count == 0) page.Children.Add(Text("暂无单集", 15));
        UpdateRows();
    }

    static Button CourseAction(string label, string symbol, Action invoke)
    {
        var content = SideLabel(label, Icon(symbol, 16));
        content.Spacing = 6;
        var button = MakeButton(content, label, invoke);
        ClearButtonChrome(button);
        button.MinHeight = 30;
        button.Padding = new Thickness(14, 4, 14, 4);
        button.CornerRadius = new CornerRadius(DesktopSize("coursePillRadius"));
        button.Background = ThemeBrush("SubtleFillColorSecondaryBrush", "backgroundSecondary");
        return button;
    }

    void AddEpisode(Course course, Episode episode)
    {
        var surface = new Border
        {
            CornerRadius = new CornerRadius(Number("radius", "thumbnail")),
            BorderThickness = new Thickness(0, 0, 0, 1),
            BorderBrush = ThemeBrush("CardStrokeColorDefaultBrush", "separator"),
            Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent),
        };
        var row = new Grid();
        surface.Child = row;
        var pill = new CoursePill();
        var label = new StackPanel { Spacing = 7 };
        label.Children.Add(Text(episode.Title, 14, FontWeights.SemiBold));
        label.Children.Add(pill.View);
        var play = RowButton(label, episode.Title, () => player.Select(course, episode, true));
        ClearHoverChrome(play);
        play.Padding = new Thickness(8, 10, 48, 10);
        row.Children.Add(play);

        var mark = MakeButton("", "标记为已听完", () => player.Mark(course, episode, store.ReadProgress(episode.Id)?.Completed != true));
        ClearHoverChrome(mark);
        mark.Width = mark.Height = 32;
        mark.MinWidth = mark.MinHeight = 0;
        mark.HorizontalAlignment = HorizontalAlignment.Right;
        mark.VerticalAlignment = VerticalAlignment.Bottom;
        mark.Margin = new Thickness(0, 0, 8, 10);
        row.Children.Add(mark);
        courseRows[episode.Id] = new(pill, mark);

        surface.PointerEntered += (_, _) => surface.Background = ThemeBrush("SubtleFillColorSecondaryBrush", "backgroundSecondary");
        surface.PointerExited += (_, _) => surface.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
        page.Children.Add(surface);
    }

    void UpdateRows()
    {
        if (closed) return;
        if (location.Label == "最近播放")
        {
            if (player.Episode is { } current && !courseRows.ContainsKey(current.Id) && store.Recent().Any(item => item.Id == current.Id))
            {
                Render();
                return;
            }
            foreach (var (episodeId, row) in courseRows)
                if (store.ReadProgress(episodeId) is { } saved) row.Pill.SetProgress(saved, saved.Duration);
            UpdateCurrentRow();
            return;
        }
        if (courseRows.Count == 0) return;
        if (FindCourse(location.Key) is not { } course) return;
        var savedProgress = store.CourseProgress(location.Key);
        foreach (var episode in course.Episodes)
        {
            if (!courseRows.TryGetValue(episode.Id, out var row)) continue;
            var progress = savedProgress.GetValueOrDefault(episode.Id) ?? new Progress(0, episode.Duration, false);
            row.Pill.SetProgress(progress, episode.Duration);
            if (row.Mark is { } mark && !Equals(mark.Tag, progress.Completed))
            {
                mark.Tag = progress.Completed;
                mark.Content = LessonIcon(progress.Completed);
                var action = progress.Completed ? "撤销已听完" : "标记为已听完";
                AutomationProperties.SetName(mark, action);
                ToolTipService.SetToolTip(mark, action);
            }
        }
        UpdateCurrentRow();
    }

    void UpdateCurrentRow()
    {
        if (closed) return;
        UpdateSpectrum();
        CoursePill? current = null;
        if (player.Episode is { } episode && courseRows.TryGetValue(episode.Id, out var row))
        {
            current = row.Pill;
            if (player.Duration > 0 && store.ReadProgress(episode.Id)?.Completed != true)
            {
                var progress = new Progress(player.Position, player.Duration, false);
                current?.SetProgress(progress, episode.Duration);
            }
        }
        if (!ReferenceEquals(activePill, current)) activePill?.SetPlayback(false, false);
        activePill = current;
        current?.SetPlayback(player.Playing, player.Loading);
    }

    sealed class CoursePill
    {
        readonly ContentControl glyph = new() { VerticalAlignment = VerticalAlignment.Center };
        readonly LoadingSpinner loading = new(14);
        readonly ProgressBar partial = new() { Width = 36, Height = 3, Maximum = 1, VerticalAlignment = VerticalAlignment.Center };
        readonly bool recent;
        bool? completed;
        public TextBlock Duration { get; } = Text("", 13);
        public SpectrumBars Spectrum { get; } = new();

        public Border View { get; } = new()
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            Background = ThemeBrush("SubtleFillColorSecondaryBrush", "backgroundSecondary"),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(9, 3, 9, 3),
        };

        public CoursePill(bool recent = false)
        {
            this.recent = recent;
            var state = new Grid { Width = 16 };
            state.Children.Add(glyph);
            state.Children.Add(Spectrum);
            state.Children.Add(loading);
            var contents = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            Duration.VerticalAlignment = VerticalAlignment.Center;
            contents.Children.Add(state);
            contents.Children.Add(partial);
            contents.Children.Add(Duration);
            View.Child = contents;
            if (recent)
            {
                View.Background = null;
                View.Padding = new Thickness(0);
                Duration.Foreground = Color("labelSecondary");
            }
            SetPlayback(false, false);
        }

        public void SetProgress(Progress progress, double knownDuration)
        {
            if (completed != progress.Completed)
            {
                completed = progress.Completed;
                glyph.Content = Icon(progress.Completed ? "refresh" : "play", 14);
            }
            Duration.Text = progress.PillLabel(knownDuration).TrimStart('✓', ' ');
            var total = progress.Duration > 0 ? progress.Duration : knownDuration;
            bool started = !recent && !progress.Completed && progress.Position > 0 && total > 0;
            partial.Visibility = started ? Visibility.Visible : Visibility.Collapsed;
            if (started) partial.Value = Math.Clamp(progress.Position / total, 0, 1);
        }

        public void SetPlayback(bool playing, bool buffering)
        {
            loading.IsActive = buffering;
            loading.Visibility = buffering ? Visibility.Visible : Visibility.Collapsed;
            Spectrum.Visibility = playing && !buffering ? Visibility.Visible : Visibility.Collapsed;
            glyph.Visibility = !playing && !buffering ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
