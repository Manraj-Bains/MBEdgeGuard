using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using EdgeGuard.MockBridge.Protocol;

namespace EdgeGuard.MockBridge;

public sealed class MockPipeServer
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly MockScenario _scenario;
    private readonly string _pipeName;

    public MockPipeServer(MockScenario scenario, string? pipeName = null)
    {
        _scenario = scenario;
        _pipeName = pipeName ?? ProtocolConstants.PipeName;
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        Console.WriteLine($"MB EdgeGuard Mock Bridge");
        Console.WriteLine($"  Scenario : {_scenario.ToString().ToUpperInvariant()}");
        Console.WriteLine($"  Pipe     : {_pipeName}");
        Console.WriteLine($"  Source   : mock (DEMO DATA)");
        Console.WriteLine("Press Ctrl+C to stop.");
        Console.WriteLine();

        while (!cancellationToken.IsCancellationRequested)
        {
            NamedPipeServerStream? server = null;
            try
            {
                server = CreateServer();
                Console.WriteLine($"[{DateTimeOffset.UtcNow:HH:mm:ss}] Waiting for dashboard connection…");
                await server.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                Console.WriteLine($"[{DateTimeOffset.UtcNow:HH:mm:ss}] Dashboard connected.");

                await ServeClientAsync(server, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (IOException ex)
            {
                Console.WriteLine($"[{DateTimeOffset.UtcNow:HH:mm:ss}] Connection closed: {ex.Message}");
                await Task.Delay(500, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[{DateTimeOffset.UtcNow:HH:mm:ss}] Error: {ex.Message}");
                await Task.Delay(1000, CancellationToken.None).ConfigureAwait(false);
            }
            finally
            {
                if (server is not null)
                {
                    await server.DisposeAsync().ConfigureAwait(false);
                }

                Console.WriteLine($"[{DateTimeOffset.UtcNow:HH:mm:ss}] Ready for reconnect.");
            }
        }
    }

    private NamedPipeServerStream CreateServer() =>
        new(
            _pipeName,
            PipeDirection.InOut,
            1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous);

    private async Task ServeClientAsync(NamedPipeServerStream server, CancellationToken cancellationToken)
    {
        var generator = new MockMarketGenerator(_scenario);
        var snapshotInterval = TimeSpan.FromMilliseconds(1000.0 / ProtocolConstants.MaxSnapshotsPerSecond);
        // Use ~5 snapshots/sec for smoother UI without exceeding the cap.
        snapshotInterval = TimeSpan.FromMilliseconds(200);
        var heartbeatEvery = 10;
        var tick = 0;

        while (!cancellationToken.IsCancellationRequested && server.IsConnected)
        {
            tick++;
            object message = tick % heartbeatEvery == 0
                ? generator.NextHeartbeat()
                : generator.NextSnapshot();

            var json = JsonSerializer.Serialize(message, JsonOptions);
            var payload = Encoding.UTF8.GetBytes(json + "\n");
            if (payload.Length > ProtocolConstants.MaxMessageBytes)
            {
                throw new InvalidOperationException("Generated message exceeds size limit.");
            }

            await server.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
            await server.FlushAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                await Task.Delay(snapshotInterval, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
