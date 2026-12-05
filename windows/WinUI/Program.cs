using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Zhibei.Desktop;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        string? address = args is [var link] ? link : null;
        string? course = address is null ? null : CourseLink.Parse(address);
        if (args.Length > 0 && course is null) return;
        using var activation = InstanceActivation.Start(address);
        if (activation is null) return;

        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(parameters =>
        {
            var dispatcher = DispatcherQueue.GetForCurrentThread();
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(dispatcher));
            _ = new DesktopApp(activation, course, dispatcher);
        });
    }
}

public sealed partial class DesktopApp : Application
{
    readonly InstanceActivation activation;
    readonly string? course;
    readonly DispatcherQueue dispatcher;
    MainWindow? window;

    internal DesktopApp(InstanceActivation activation, string? course, DispatcherQueue dispatcher)
    {
        this.activation = activation;
        this.course = course;
        this.dispatcher = dispatcher;
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        window = new MainWindow(course);
        window.Activate();
        _ = activation.Listen(id => dispatcher.TryEnqueue(() => window.OpenCourseLink(id)));
    }
}
