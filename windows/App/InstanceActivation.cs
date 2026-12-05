using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;
using System.Threading.Channels;
using Microsoft.Win32.SafeHandles;

namespace Zhibei.Desktop;

[SupportedOSPlatform("windows")]
sealed class InstanceActivation : IDisposable
{
    readonly CancellationTokenSource stopping = new();

    readonly NamedPipeServerStream server;
    readonly Channel<string?> pending = Channel.CreateUnbounded<string?>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });

    InstanceActivation(NamedPipeServerStream server)
    {
        this.server = server;
        _ = Receive();
    }

    // Windows starts a new process for every protocol activation. Keep one player and database owner per session.
    public static InstanceActivation? Start(string? address)
    {
        using var user = WindowsIdentity.GetCurrent();
        using var process = Process.GetCurrentProcess();
        // Route a second launch to the same distribution when both are installed.
        string channel = AppDistribution.StoreManaged ? "com.zhibeifw.app.store" : "com.zhibeifw.app";
        string name = $"{channel}.{user.User!.Value}.{process.SessionId}";
        return Start(address, name);
    }

    internal static InstanceActivation? Start(string? address, string name)
    {
        var waiting = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                return new(new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Message,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | PipeOptions.FirstPipeInstance));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
                try { client.Connect(1000); }
                catch (TimeoutException) when (waiting.Elapsed < TimeSpan.FromSeconds(30))
                {
                    // If the previous owner closed meanwhile, the next pass can become the primary instance.
                    continue;
                }
                if (GetNamedPipeServerProcessId(client.SafePipeHandle, out uint processId)) AllowSetForegroundWindow(processId);
                client.Write(address is null ? [0] : Encoding.UTF8.GetBytes(address));
                return null;
            }
        }
    }

    public async Task Listen(Action<string?> activate)
    {
        await foreach (var id in pending.Reader.ReadAllAsync().ConfigureAwait(false))
            activate(id);
    }

    async Task Receive()
    {
        var token = stopping.Token;
        byte[] buffer = new byte[CourseLink.MaxLength + 1];
        try
        {
            while (!token.IsCancellationRequested)
            {
                await server.WaitForConnectionAsync(token).ConfigureAwait(false);
                using var request = CancellationTokenSource.CreateLinkedTokenSource(token);
                request.CancelAfter(TimeSpan.FromSeconds(2));
                try
                {
                    int length = await server.ReadAsync(buffer.AsMemory(), request.Token).ConfigureAwait(false);
                    if (length == 1 && buffer[0] == 0) pending.Writer.TryWrite(null);
                    else if (length is > 0 and <= CourseLink.MaxLength && server.IsMessageComplete &&
                        CourseLink.Parse(Encoding.UTF8.GetString(buffer, 0, length)) is {} id)
                        pending.Writer.TryWrite(id);
                }
                catch (OperationCanceledException) when (request.IsCancellationRequested) { }
                catch (IOException error) { Trace.TraceWarning(error.Message); }
                finally { if (!token.IsCancellationRequested) server.Disconnect(); }
            }
        }
        catch (Exception error) when (token.IsCancellationRequested && (error is OperationCanceledException or ObjectDisposedException)) { }
        catch (IOException error) { Trace.TraceWarning(error.Message); }
        finally { pending.Writer.TryComplete(); }
    }

    public void Dispose()
    {
        stopping.Cancel();
        server.Dispose();
        stopping.Dispose();
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool AllowSetForegroundWindow(uint processId);
}
