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
        return MockScenario.Wait;

    return args[0].Trim().ToLowerInvariant() switch
    {
        "wait" => MockScenario.Wait,
        "blocked" => MockScenario.Blocked,
        "ready" => MockScenario.Ready,
        "context" or "context-loading" => MockScenario.ContextLoading,
        "trend" or "trending-up" => MockScenario.TrendingUp,
        "trending-down" => MockScenario.TrendingDown,
        "range" or "ranging" => MockScenario.Ranging,
        "low-volume" => MockScenario.LowVolume,
        "high-volatility" => MockScenario.HighVolatility,
        "news-blocked" => MockScenario.NewsBlocked,
        "risk-blocked" => MockScenario.RiskBlocked,
        "candidate" or "candidate-observed" => MockScenario.CandidateObserved,
        "validation-disabled" => MockScenario.ValidationDisabled,
        "eligible" or "setup-eligible" => MockScenario.SetupEligibleDemo,
        _ => throw new ArgumentException(
            $"Unknown scenario '{args[0]}'. See README mock:* commands.")
    };
}
