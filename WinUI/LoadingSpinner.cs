using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;

namespace Zhibei.Desktop;

internal sealed partial class MainWindow
{
    sealed class LoadingSpinner : Grid
    {
        readonly Canvas wheel = new() { Width = 24, Height = 24, RenderTransformOrigin = new(.5, .5) };
        readonly Storyboard animation = new() { RepeatBehavior = RepeatBehavior.Forever };
        bool active;

        public LoadingSpinner(double size)
        {
            Width = Height = size;
            VerticalAlignment = VerticalAlignment.Center;
            IsHitTestVisible = false;
            AutomationProperties.SetName(this, "正在加载");
            var rotation = new RotateTransform();
            wheel.RenderTransform = rotation;
            var steps = new DoubleAnimationUsingKeyFrames { Duration = new Duration(TimeSpan.FromSeconds(.8)) };
            var foreground = ThemeBrush("TextFillColorSecondaryBrush", "labelSecondary");
            for (int index = 0; index < 8; index++)
            {
                var angle = index * Math.PI / 4;
                wheel.Children.Add(new Line
                {
                    X1 = 12 + 9.5 * Math.Sin(angle), Y1 = 12 - 9.5 * Math.Cos(angle),
                    X2 = 12 + 5.5 * Math.Sin(angle), Y2 = 12 - 5.5 * Math.Cos(angle),
                    Opacity = index == 0 ? 1 : .12 + .11 * index, Stroke = foreground, StrokeThickness = 2.5,
                    StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                });
                steps.KeyFrames.Add(new DiscreteDoubleKeyFrame { KeyTime = KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(100 * index)), Value = 45 * index });
            }
            Storyboard.SetTarget(steps, rotation);
            Storyboard.SetTargetProperty(steps, nameof(RotateTransform.Angle));
            animation.Children.Add(steps);
            Children.Add(new Viewbox { Child = wheel });
            Loaded += (_, _) => UpdateAnimation();
            Unloaded += (_, _) => animation.Stop();
        }

        public bool IsActive
        {
            set
            {
                if (value == active) return;
                active = value;
                UpdateAnimation();
            }
        }

        void UpdateAnimation()
        {
            if (active && IsLoaded && new Windows.UI.ViewManagement.UISettings().AnimationsEnabled) animation.Begin();
            else animation.Stop();
        }
    }
}
