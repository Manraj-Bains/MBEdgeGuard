using EdgeGuard.Analytics;

namespace EdgeGuard.Opportunity;

public static class ExplanationBuilder
{
    public static string TrendPullback(
        OpportunityEvaluationContext ctx,
        OpportunityDirection dir,
        bool triggerMet,
        decimal? trigger)
    {
        var side = dir == OpportunityDirection.Long ? "upward" : "downward";
        var vwap = ctx.Vwap is null ? "VWAP unavailable" :
            ctx.Last is null ? "price unavailable" :
            ctx.Last > ctx.Vwap ? "Price remains above VWAP" : "Price remains below VWAP";
        var conf = triggerMet
            ? $"Completed 1m confirmation closed beyond trigger{(trigger is null ? "" : $" {trigger:0.00}")}."
            : ctx.LatestCompleted1mClose is null
                ? "Completed 1m confirmation is unavailable — the forming candle is not used as confirmation."
                : $"Completed 1m confirmation has not closed beyond trigger{(trigger is null ? "" : $" {trigger:0.00}")} yet.";
        var news = OpportunitySafetyGates.NewsDisplayLabel(ctx);
        var fresh = OpportunityFeatures.PrimariesStale(ctx) ? "Data is stale." : "Primary series are fresh.";
        return $"{vwap} in a {side} 15-minute structure. {conf} {fresh} {news}. This is an unvalidated research candidate unless an approved report binds this pattern version.";
    }

    public static string VwapReclaim(OpportunityEvaluationContext ctx, OpportunityDirection dir, bool triggerMet) =>
        triggerMet
            ? $"A VWAP {(dir == OpportunityDirection.Long ? "reclaim" : "loss")} is confirmed by a completed bar. {OpportunitySafetyGates.NewsDisplayLabel(ctx)}."
            : $"VWAP {(dir == OpportunityDirection.Long ? "reclaim" : "rejection through VWAP")} is developing; completed close confirmation is still missing. Forming bars are ignored. {OpportunitySafetyGates.NewsDisplayLabel(ctx)}.";

    public static string VwapRejection(OpportunityEvaluationContext ctx, OpportunityDirection dir, bool triggerMet) =>
        triggerMet
            ? $"VWAP rejection {(dir == OpportunityDirection.Long ? "long" : "short")} response confirmed on a completed 1m bar. {OpportunitySafetyGates.NewsDisplayLabel(ctx)}."
            : $"Price is approaching VWAP for a possible rejection. Waiting for a completed 1m response candle. {OpportunitySafetyGates.NewsDisplayLabel(ctx)}.";

    public static string RangeBreakout(OpportunityEvaluationContext ctx, OpportunityDirection dir, bool triggerMet, bool broke) =>
        triggerMet
            ? $"Range breakout {(dir == OpportunityDirection.Long ? "above" : "below")} completed with retest hold. Initial breakout alone is never Ready. {OpportunitySafetyGates.NewsDisplayLabel(ctx)}."
            : broke
                ? "Breakout detected; retest/hold confirmation on completed bars is still missing."
                : "Watching for range definition and breakout. Forming candles cannot confirm.";

    public static string FailedBreakout(OpportunityEvaluationContext ctx, OpportunityDirection dir, bool triggerMet) =>
        triggerMet
            ? $"Failed breakout reclaim confirmed for {(dir == OpportunityDirection.Long ? "long" : "short")}. Separate from continuation setups. {OpportunitySafetyGates.NewsDisplayLabel(ctx)}."
            : "Waiting for a failed break and completed reclaim of the broken level.";

    public static string Compression(OpportunityEvaluationContext ctx, OpportunityDirection dir, bool triggerMet) =>
        triggerMet
            ? $"Compression expansion {(dir == OpportunityDirection.Long ? "long" : "short")} confirmed on a completed close beyond the boundary. {OpportunitySafetyGates.NewsDisplayLabel(ctx)}."
            : "Compression is being measured; expansion confirmation requires a completed close beyond the boundary.";

    public static string PrimaryStatusLabel(OpportunityCandidate? best) =>
        LiveDecisionComposer.HomeStatusLabel(best, best);
}
