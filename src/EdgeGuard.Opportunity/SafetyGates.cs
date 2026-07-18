using EdgeGuard.Analytics;

namespace EdgeGuard.Opportunity;

public static class OpportunitySafetyGates
{
    public static List<string> EvaluateHardBlocks(OpportunityEvaluationContext ctx)
    {
        var blocks = new List<string>();
        if (!ctx.BridgeConnected)
            blocks.Add("Bridge is not connected.");
        if (ctx.PipeStale)
            blocks.Add("Pipe snapshots are stale.");
        if (OpportunityFeatures.PrimariesStale(ctx))
            blocks.Add("Primary multi-timeframe series are stale.");
        if (!OpportunityFeatures.PrimariesHealthy(ctx) && !OpportunityFeatures.PrimariesStale(ctx))
            blocks.Add("Primary 1m/5m/15m series are not healthy and fresh.");
        if (OpportunityFeatures.HasFutureTimestamp(ctx))
            blocks.Add("A source timestamp is in the future.");
        if (ctx.Last is null or <= 0)
            blocks.Add("Price is missing or not positive.");
        if (string.IsNullOrWhiteSpace(ctx.Instrument))
            blocks.Add("Instrument mapping is unknown.");

        if (ctx.NewsStatus == NewsProtectionStatus.Blocked)
            blocks.Add(ctx.NewsExplanation ?? "High-impact news blackout is active.");

        if (ctx.Config.NewsPolicy == NewsPolicy.BlockIfUnknown
            && ctx.NewsStatus is NewsProtectionStatus.Unavailable or NewsProtectionStatus.Stale)
            blocks.Add(ctx.NewsExplanation ?? "News status unavailable (policy: block-if-unknown).");

        return blocks;
    }

    public static string NewsDisplayLabel(OpportunityEvaluationContext ctx) =>
        ctx.NewsStatus switch
        {
            NewsProtectionStatus.Clear => "News clear (imported calendar)",
            NewsProtectionStatus.Blocked => "News blackout active",
            NewsProtectionStatus.Stale => "News status unavailable (stale calendar)",
            _ => "News status unavailable"
        };
}
