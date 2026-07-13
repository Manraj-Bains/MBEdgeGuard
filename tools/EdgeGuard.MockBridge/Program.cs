using EdgeGuard.MockBridge;
using EdgeGuard.MockBridge.Protocol;

var scenario = ParseScenario(args);
using var cts = new CancellationTokenSource();

Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
    Console.WriteLine();
    Console.WriteLine("Shutting down…");
};

var server = new MockPipeServer(scenario);
await server.RunAsync(cts.Token);

static MockScenario ParseScenario(string[] args)
{
    if (args.Length == 0)
    {
        return MockScenario.Wait;
    }

    return args[0].Trim().ToLowerInvariant() switch
    {
        "wait" => MockScenario.Wait,
        "blocked" => MockScenario.Blocked,
        "ready" => MockScenario.Ready,
        _ => throw new ArgumentException(
            $"Unknown scenario '{args[0]}'. Use: wait | blocked | ready")
    };
}
