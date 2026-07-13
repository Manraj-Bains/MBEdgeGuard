using EdgeGuard.MockBridge.Protocol;

namespace EdgeGuard.MockBridge;

public sealed class MockMarketGenerator
{
    private readonly MockScenario _scenario;
    private readonly Random _random = new(42);
    private long _sequence;
    private decimal _last = 22450.00m;
    private long _sessionVolume = 125_000;

    public MockMarketGenerator(MockScenario scenario)
    {
        _scenario = scenario;
    }

    public long CurrentSequence => _sequence;

    public SnapshotMessage NextSnapshot()
    {
        _sequence++;
        StepPrice();
        _sessionVolume += _random.Next(1, 18);

        var (bid, ask) = QuoteAround(_last);

        return new SnapshotMessage
        {
            Sequence = _sequence,
            SentAtUtc = DateTimeOffset.UtcNow,
            Connection = new ConnectionInfo
            {
                State = "live",
                Provider = "MB EdgeGuard Mock Bridge"
            },
            Market = new MarketInfo
            {
                Instrument = "MNQ DEMO",
                Last = _last,
                Bid = bid,
                Ask = ask,
                SessionVolume = _sessionVolume,
                Direction = DirectionForScenario(),
                Activity = ActivityForScenario(),
                Speed = SpeedForScenario(),
                Condition = ConditionForScenario()
            },
            Decision = DecisionForScenario(),
            Risk = new RiskInfo
            {
                AccountName = null,
                Position = "flat",
                Quantity = 0,
                UnrealizedPnl = null,
                BufferRemaining = null,
                MaximumPlannedRisk = null,
                SuggestedContracts = null
            }
        };
    }

    public HeartbeatMessage NextHeartbeat()
    {
        _sequence++;
        return new HeartbeatMessage
        {
            Sequence = _sequence,
            SentAtUtc = DateTimeOffset.UtcNow
        };
    }

    private void StepPrice()
    {
        // Slowly changing: -2 to +2 ticks most of the time
        var ticks = _random.Next(-2, 3);
        if (_scenario == MockScenario.Ready)
        {
            ticks = _random.Next(0, 3); // mild upward drift for demo visual
        }

        _last = RoundToTick(_last + ticks * ProtocolConstants.TickSize);

        // Keep within a calm demo band
        if (_last < 22300m) _last = 22300m;
        if (_last > 22600m) _last = 22600m;
    }

    public static (decimal Bid, decimal Ask) QuoteAround(decimal last)
    {
        var rounded = RoundToTick(last);
        var bid = rounded;
        var ask = rounded;

        // Occasionally widen by one tick on either side while preserving bid <= last <= ask
        // Default: bid = last, ask = last (valid). Prefer a one-tick spread for realism.
        ask = RoundToTick(rounded + ProtocolConstants.TickSize);
        // Ensure invariants
        if (bid > rounded) bid = rounded;
        if (ask < rounded) ask = rounded;
        return (bid, ask);
    }

    public static decimal RoundToTick(decimal price)
    {
        var ticks = Math.Round(price / ProtocolConstants.TickSize, MidpointRounding.AwayFromZero);
        return ticks * ProtocolConstants.TickSize;
    }

    public static bool IsValidTickIncrement(decimal price) =>
        price % ProtocolConstants.TickSize == 0;

    private string DirectionForScenario() =>
        _scenario switch
        {
            MockScenario.Ready => "up",
            MockScenario.Blocked => "unclear",
            _ => "unclear"
        };

    private string ActivityForScenario() =>
        _scenario switch
        {
            MockScenario.Ready => "normal",
            MockScenario.Blocked => "quiet",
            _ => "normal"
        };

    private string SpeedForScenario() =>
        _scenario switch
        {
            MockScenario.Ready => "normal",
            MockScenario.Blocked => "slow",
            _ => "normal"
        };

    private string ConditionForScenario() =>
        _scenario switch
        {
            MockScenario.Ready => "trending",
            MockScenario.Blocked => "unclear",
            _ => "ranging"
        };

    private DecisionInfo DecisionForScenario() =>
        _scenario switch
        {
            MockScenario.Ready => new DecisionInfo
            {
                State = "ready",
                Headline = "DEMO SETUP AVAILABLE",
                Explanation =
                    "DEMO — NOT VALIDATED TRADING ADVICE. This is simulated market data for interface testing only. No profitability has been established.",
                WhatToWaitFor = [],
                Blockers = []
            },
            MockScenario.Blocked => new DecisionInfo
            {
                State = "blocked",
                Headline = "TRADING BLOCKED (DEMO)",
                Explanation =
                    "A simulated safety window is active. This is demo information only — not a live event calendar or trading advice.",
                WhatToWaitFor =
                [
                    "Wait until the simulated safety window ends",
                    "Confirm the local bridge scenario is intentional"
                ],
                Blockers =
                [
                    "Simulated high-impact event safety window (DEMO)"
                ]
            },
            _ => new DecisionInfo
            {
                State = "wait",
                Headline = "WAIT FOR A BETTER SETUP",
                Explanation = "The simulated market currently has no clear direction.",
                WhatToWaitFor =
                [
                    "Price must leave the current range",
                    "Market activity must improve"
                ],
                Blockers = []
            }
        };
}
