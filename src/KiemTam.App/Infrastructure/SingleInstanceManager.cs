using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

namespace KiemTam.App.Infrastructure;

public sealed class SingleInstanceManager : IDisposable
{
    private readonly Mutex _mutex;
    private readonly string _pipeName;
    private readonly CancellationTokenSource _cts = new();
    private readonly bool _isPrimaryInstance;
    private Task? _listenTask;
    private int _disposed;

    public event EventHandler? ActivationRequested;

    public bool IsPrimaryInstance => _isPrimaryInstance;

    public SingleInstanceManager(string? scopeOverride = null)
    {
        var rawScope = string.IsNullOrWhiteSpace(scopeOverride)
            ? GetCurrentUserScope()
            : scopeOverride.Trim();
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawScope)))[..16];

        _pipeName = $"KiemTam.Activate.{hash}";
        var mutexName = $@"Local\KiemTam.SingleInstance.{hash}";

        _mutex = new Mutex(initiallyOwned: true, name: mutexName, out var createdNew);
        _isPrimaryInstance = createdNew;
    }

    public void StartListening()
    {
        if (!_isPrimaryInstance || _listenTask != null)
            return;

        _listenTask = Task.Run(() => ListenLoopAsync(_cts.Token));
    }

    public bool NotifyExistingInstance(int timeoutMs = 1500)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", _pipeName, PipeDirection.Out);
            client.Connect(timeoutMs);
            using var writer = new StreamWriter(client, Encoding.UTF8) { AutoFlush = true };
            writer.WriteLine("ACTIVATE");
            return true;
        }
        catch
        {
            return false;
        }
    }

    private async Task ListenLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var server = new NamedPipeServerStream(
                    _pipeName,
                    PipeDirection.In,
                    maxNumberOfServerInstances: 1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous);

                await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
                using var reader = new StreamReader(server, Encoding.UTF8);
                var message = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                if (string.Equals(message?.Trim(), "ACTIVATE", StringComparison.OrdinalIgnoreCase))
                {
                    ActivationRequested?.Invoke(this, EventArgs.Empty);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                if (ct.IsCancellationRequested)
                    break;
                try { await Task.Delay(150, ct).ConfigureAwait(false); } catch { break; }
            }
        }
    }

    private static string GetCurrentUserScope()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return identity.User?.Value ?? Environment.UserName;
        }
        catch
        {
            return Environment.UserName;
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        _cts.Cancel();
        try { _listenTask?.Wait(300); } catch { }
        _cts.Dispose();
        if (_isPrimaryInstance)
        {
            try { _mutex.ReleaseMutex(); } catch { }
        }
        _mutex.Dispose();
    }
}
