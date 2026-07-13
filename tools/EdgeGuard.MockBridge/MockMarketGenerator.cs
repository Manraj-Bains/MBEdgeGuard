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
            Risk = RiskForScenario(),
            Context = ContextForScenario()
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
            MockScenario.Ready or MockScenario.TrendingUp or MockScenario.SetupEligibleDemo or MockScenario.CandidateObserved => "up",
            MockScenario.TrendingDown => "down",
            _ => "unclear"
        };

    private string ActivityForScenario() =>
        _scenario switch
        {
            MockScenario.LowVolume => "quiet",
            MockScenario.HighVolatility or MockScenario.TrendingUp or MockScenario.TrendingDown => "very_active",
            MockScenario.Blocked or MockScenario.NewsBlocked => "quiet",
            _ => "normal"
        };

    private string SpeedForScenario() =>
        _scenario switch
        {
            MockScenario.HighVolatility => "fast",
            MockScenario.LowVolume or MockScenario.Blocked => "slow",
            _ => "normal"
        };

    private string ConditionForScenario() =>
        _scenario switch
        {
            MockScenario.Ready or MockScenario.TrendingUp or MockScenario.TrendingDown or MockScenario.SetupEligibleDemo => "trending",
            MockScenario.Ranging or MockScenario.Wait => "ranging",
            _ => "unclear"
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
            MockScenario.SetupEligibleDemo => new DecisionInfo
            {
                State = "ready",
                Headline = "SETUP ELIGIBLE",
                Explanation =
                    "DEMO — NOT VALIDATED TRADING ADVICE. Simulated evidence-gated eligibility for UI testing only. Profitability has not been established.",
                WhatToWaitFor = [],
                Blockers = []
            },
            MockScenario.Blocked or MockScenario.NewsBlocked => new DecisionInfo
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
                    _scenario == MockScenario.NewsBlocked
                        ? "Simulated high-impact economic event safety window (DEMO)"
                        : "Simulated high-impact event safety window (DEMO)"
                ]
            },
            MockScenario.RiskBlocked => new DecisionInfo
            {
                State = "blocked",
                Headline = "RISK BLOCKED (DEMO)",
                Explanation = "Simulated account-risk lockout. DEMO DATA only.",
                WhatToWaitFor = ["Wait for risk lockout to clear in the selected risk profile"],
                Blockers = ["Simulated daily loss / consecutive-loss lockout (DEMO)"]
            },
            MockScenario.ContextLoading => new DecisionInfo
            {
                State = "wait",
                Headline = "DATA LOADING",
                Explanation = "Simulated multi-timeframe history is still loading. DEMO DATA.",
                WhatToWaitFor = ["Wait for historical bar bootstrap to finish"],
                Blockers = []
            },
            MockScenario.CandidateObserved or MockScenario.ValidationDisabled => new DecisionInfo
            {
                State = "wait",
                Headline = "CANDIDATE SETUP OBSERVED",
                Explanation = "This setup is being recorded for research. Live trade guidance is not enabled. DEMO DATA.",
                WhatToWaitFor = ["Import and activate a reviewed research report before guidance can unlock"],
                Blockers = _scenario == MockScenario.ValidationDisabled
                    ? ["Evidence-gated guidance is disabled"]
                    : []
            },
            MockScenario.TrendingUp => new DecisionInfo
            {
                State = "wait",
                Headline = "CONTEXT ACTIVE",
                Explanation = "Simulated upward context is active. No validated guidance. DEMO DATA.",
                WhatToWaitFor = ["Wait for a researched candidate setup"],
                Blockers = []
            },
            MockScenario.TrendingDown => new DecisionInfo
            {
                State = "wait",
                Headline = "CONTEXT ACTIVE",
                Explanation = "Simulated downward context is active. No validated guidance. DEMO DATA.",
                WhatToWaitFor = ["Wait for a researched candidate setup"],
                Blockers = []
            },
            MockScenario.Ranging or MockScenario.LowVolume or MockScenario.HighVolatility => new DecisionInfo
            {
                State = "wait",
                Headline = "WAIT FOR A BETTER SETUP",
                Explanation = "Simulated market context is not offering a clear researched candidate. DEMO DATA.",
                WhatToWaitFor =
                [
                    "Price structure must improve",
                    "Activity/volatility filters must clear"
                ],
                Blockers = []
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

    private RiskInfo RiskForScenario() =>
        _scenario switch
        {
            MockScenario.RiskBlocked => new RiskInfo
            {
                AccountName = "SIM DEMO",
                Position = "flat",
                Quantity = 0,
                UnrealizedPnl = -520m,
                BufferRemaining = null,
                MaximumPlannedRisk = 100m,
                SuggestedContracts = null
            },
            MockScenario.SetupEligibleDemo or MockScenario.Ready => new RiskInfo
            {
                AccountName = "SIM DEMO",
                Position = "flat",
                Quantity = 0,
                UnrealizedPnl = 0m,
                BufferRemaining = 1800m,
                MaximumPlannedRisk = 100m,
                SuggestedContracts = 1
            },
            _ => new RiskInfo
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

    private MarketContextInfo ContextForScenario()
    {
        var loading = _scenario == MockScenario.ContextLoading;
        var healthy = !loading;
        var news = _scenario switch
        {
            MockScenario.NewsBlocked => "blocked",
            _ => "unavailable"
        };
        return new MarketContextInfo
        {
            AnalyticsVersion = "analytics-1.0.0",
            StrategyVersion = "strategy-tcp-1.0.0",
            SeriesHealth = new SeriesHealthInfo
            {
                M1 = loading ? "Loading" : "Healthy",
                M5 = loading ? "Loading" : "Healthy",
                M15 = loading ? "Loading" : "Healthy",
                ConfM1 = healthy ? "Healthy" : "Loading",
                ConfM5 = healthy ? "Healthy" : "Loading"
            },
            Vwap = healthy ? _last - 2.5m : null,
            Atr1 = healthy ? 4.5m : null,
            Atr5 = healthy ? 9.0m : null,
            Atr15 = healthy ? 14.0m : null,
            TrendEfficiency = healthy ? (_scenario is MockScenario.TrendingUp or MockScenario.TrendingDown or MockScenario.SetupEligibleDemo ? 0.72m : 0.28m) : null,
            RelativeVolume = _scenario == MockScenario.LowVolume ? 0.45m : healthy ? 1.1m : null,
            VwapCrossings = _scenario == MockScenario.Ranging ? 5 : 1,
            NewsStatus = news,
            NewsExplanation = news == "blocked"
                ? "Simulated high-impact event safety window (DEMO DATA)."
                : "Economic-event protection is unavailable because no current calendar has been imported.",
            CandidateObserved = _scenario is MockScenario.CandidateObserved or MockScenario.ValidationDisabled or MockScenario.SetupEligibleDemo,
            ValidationStatus = _scenario == MockScenario.SetupEligibleDemo ? "demo-not-validated" : "disabled",
            ConfirmationInstrument = "ES DEMO",
            ConfirmationAgreement = healthy ? "agrees" : "unavailable",
            StopDistancePoints = healthy ? 12m : null,
            PointValue = 2m
        };
    }
}
