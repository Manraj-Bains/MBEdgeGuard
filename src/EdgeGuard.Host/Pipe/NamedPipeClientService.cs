using System.IO;
using System.IO.Pipes;
using System.Text;
using EdgeGuard.Host.Protocol;

namespace EdgeGuard.Host.Pipe;

public sealed class NamedPipeClientService : IAsyncDisposable
{
    private readonly string _pipeName;
    private NamedPipeClientStream? _stream;

    public NamedPipeClientService(string? pipeName = null)
    {
        _pipeName = pipeName ?? ProtocolConstants.PipeName;
    }

    public bool IsConnected => _stream?.IsConnected == true;

    public event Action? Connected;
    public event Action? Disconnected;
    public event Action<string>? MessageReceived;
    public event Action<string>? ErrorOccurred;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var backoffMs = 250;
        const int maxBackoffMs = 5_000;

        while (!cancellationToken.IsCancellationRequested)
        {
            NamedPipeClientStream? stream = null;
            try
            {
                stream = new NamedPipeClientStream(
                    ".",
                    _pipeName,
                    PipeDirection.InOut,
                    PipeOptions.Asynchronous);

                await stream.ConnectAsync(2_000, cancellationToken).ConfigureAwait(false);
                stream.ReadMode = PipeTransmissionMode.Byte;
                _stream = stream;
                backoffMs = 250;
                Connected?.Invoke();

                await ReadLoopAsync(stream, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (TimeoutException)
            {
                // No server yet — reconnect with backoff.
            }
            catch (IOException ex)
            {
                ErrorOccurred?.Invoke(ex.Message);
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke(ex.Message);
            }
            finally
            {
                var wasConnected = _stream is not null;
                _stream = null;
                if (stream is not null)
                {
                    await stream.DisposeAsync().ConfigureAwait(false);
                }

                if (wasConnected)
                {
                    Disconnected?.Invoke();
                }
            }

            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            try
            {
                await Task.Delay(backoffMs, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            backoffMs = Math.Min(maxBackoffMs, backoffMs * 2);
        }
    }

    private async Task ReadLoopAsync(NamedPipeClientStream stream, CancellationToken cancellationToken)
    {
        var buffer = new byte[4096];
        var framer = new NdjsonFramer();

        while (!cancellationToken.IsCancellationRequested && stream.IsConnected)
        {
            int read;
            try
            {
                read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (IOException)
            {
                break;
            }

            if (read == 0)
            {
                break;
            }

            try
            {
                foreach (var message in framer.Push(buffer.AsSpan(0, read)))
                {
                    MessageReceived?.Invoke(message);
                }
            }
            catch (OversizedMessageException ex)
            {
                ErrorOccurred?.Invoke(ex.Message);
                framer.Reset();
            }
        }
    }

    public async Task WriteLineAsync(string line, CancellationToken cancellationToken = default)
    {
        var stream = _stream;
        if (stream is null || !stream.IsConnected)
        {
            return;
        }

        var payload = Encoding.UTF8.GetBytes(line.EndsWith('\n') ? line : line + "\n");
        if (payload.Length > ProtocolConstants.MaxMessageBytes)
        {
            throw new OversizedMessageException(payload.Length);
        }

        await stream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        if (_stream is not null)
        {
            await _stream.DisposeAsync().ConfigureAwait(false);
            _stream = null;
        }
    }
}
