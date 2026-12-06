using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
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
        using var activation = StartOrForward(address);
        if (activation is null) return;

        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(parameters =>
        {
            var dispatcher = DispatcherQueue.GetForCurrentThread();
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(dispatcher));
            _ = new DesktopApp(activation, course, dispatcher);
        });
    }

    static InstanceActivation? StartOrForward(string? address)
    {
        try { return InstanceActivation.Start(address); }
        catch (Exception error) when (error is TimeoutException or IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning(error.Message);
            MessageBoxW(IntPtr.Zero, "暂时无法连接到已打开的智悲佛网窗口，请稍后重试。", "智悲佛网", 0x30);
            return null;
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int MessageBoxW(IntPtr owner, string text, string caption, uint type);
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
