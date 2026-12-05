using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using System.Runtime.Versioning;
using System.Threading.Channels;
using Zhibei.Desktop;

[SupportedOSPlatform("windows")]
static class ActivationTests
{
    internal static async Task<bool> ForwardDuringStartup()
    {
        string name = "ZhibeiFW.Tests." + Guid.NewGuid().ToString("N");
        using var primary = InstanceActivation.Start(null, name) ?? throw new Exception("未取得测试实例");
        using var first = Launch(name, "first");
        using var second = Launch(name, "second");
        // Deliberately keep the window unavailable past the old three-second connection limit.
        await Task.Delay(TimeSpan.FromSeconds(5));
        var received = Channel.CreateUnbounded<string?>();
        _ = primary.Listen(id => received.Writer.TryWrite(id));
        await Task.WhenAll(first.WaitForExitAsync(), second.WaitForExitAsync()).WaitAsync(TimeSpan.FromSeconds(15));
        if (first.ExitCode != 0 || second.ExitCode != 0) return false;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var ids = new[] { await received.Reader.ReadAsync(deadline.Token), await received.Reader.ReadAsync(deadline.Token) };
        return ids.Contains("first") && ids.Contains("second");
    }

    internal static async Task<bool> ForwardAfterBusyPipe()
    {
        string name = "ZhibeiFW.Tests." + Guid.NewGuid().ToString("N");
        using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Message,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | PipeOptions.FirstPipeInstance);
        using var blocker = new NamedPipeClientStream(".", name, PipeDirection.InOut);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var accept = server.WaitForConnectionAsync(deadline.Token);
        blocker.Connect(1000);
        await accept;
        using var next = Launch(name, "waiting");
        await Task.Delay(TimeSpan.FromSeconds(5), deadline.Token);
        server.Disconnect();
        await server.WaitForConnectionAsync(deadline.Token);
        var message = new byte[Zhibei.CourseLink.MaxLength + 1];
        int bytes = await server.ReadAsync(message.AsMemory(), deadline.Token);
        await next.WaitForExitAsync(deadline.Token);
        return next.ExitCode == 0 && Encoding.UTF8.GetString(message, 0, bytes) == "zhibeifw://series?id=waiting";
    }

    static Process Launch(string name, string id)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        if (Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(typeof(ActivationTests).Assembly.Location);
        start.ArgumentList.Add("--forward-course");
        start.ArgumentList.Add(name);
        start.ArgumentList.Add("zhibeifw://series?id=" + id);
        return Process.Start(start)!;
    }
}
