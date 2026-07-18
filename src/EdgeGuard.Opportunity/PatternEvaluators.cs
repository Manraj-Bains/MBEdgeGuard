using EdgeGuard.Analytics;

namespace EdgeGuard.Opportunity;

public static class PatternEvaluators
{
    public static IReadOnlyList<OpportunityCandidate> EvaluateAll(OpportunityEvaluationContext ctx)
    {
        var hard = OpportunitySafetyGates.EvaluateHardBlocks(ctx);
        var list = new List<OpportunityCandidate>();
        var cfg = ctx.Config;

        void AddIfEnabled(OpportunityPatternId id, Func<OpportunityDirection, OpportunityCandidate> factory)
        {
            if (!cfg.PatternEnabled.GetValueOrDefault(id.ToString(), true))
                return;
            list.Add(factory(OpportunityDirection.Long));
            list.Add(factory(OpportunityDirection.Short));
        }

        AddIfEnabled(OpportunityPatternId.TrendPullbackContinuation, d => TrendPullback(ctx, d, hard));
        AddIfEnabled(OpportunityPatternId.VwapReclaim, d => VwapReclaim(ctx, d, hard));
        AddIfEnabled(OpportunityPatternId.VwapRejection, d => VwapRejection(ctx, d, hard));
        AddIfEnabled(OpportunityPatternId.RangeBreakoutRetest, d => RangeBreakout(ctx, d, hard));
        AddIfEnabled(OpportunityPatternId.FailedBreakoutReversal, d => FailedBreakout(ctx, d, hard));
        AddIfEnabled(OpportunityPatternId.CompressionExpansion, d => Compression(ctx, d, hard));
        return list;
    }

    private static OpportunityCandidate TrendPullback(
        OpportunityEvaluationContext ctx,
        OpportunityDirection dir,
        List<string> hard)
    {
        var cfg = ctx.Config;
        var rejections = new List<string>();
        var isLong = dir == OpportunityDirection.Long;
        var trendOk = isLong
            ? ctx.Direction15m == MarketDirectionObservation.Upward
            : ctx.Direction15m == MarketDirectionObservation.Downward;
        var midOk = isLong
            ? ctx.Direction5m is MarketDirectionObservation.Upward or MarketDirectionObservation.Unclear
            : ctx.Direction5m is MarketDirectionObservation.Downward or MarketDirectionObservation.Unclear;
        var effOk = ctx.TrendEfficiency15m is >= 0 && ctx.TrendEfficiency15m >= cfg.MinTrendEfficiency15m;
        var priceVsVwap = ctx.Last is not null && ctx.Vwap is not null
            && (isLong ? ctx.Last > ctx.Vwap : ctx.Last < ctx.Vwap);
        var nearVwap = ctx.Last is not null && ctx.Vwap is not null && ctx.Atr5 is > 0
            && Math.Abs(ctx.Last.Value - ctx.Vwap.Value) / ctx.Atr5.Value <= cfg.MaxPullbackToVwapAtr;
        var swing = isLong ? ctx.SwingLow5m : ctx.SwingHigh5m;
        var activityOk = ctx.Activity is not MarketActivityObservation.Quiet;

        decimal? trigger = isLong
            ? ctx.LatestCompleted1mHigh ?? (nearVwap ? ctx.Last : null)
            : ctx.LatestCompleted1mLow ?? (nearVwap ? ctx.Last : null);
        var completedClose = ctx.LatestCompleted1mClose;
        var triggerMet = trigger is not null && completedClose is not null
            && (isLong ? completedClose > trigger : completedClose < trigger)
            && !OpportunityFeatures.FormingWouldBeMisusedAsConfirmation(ctx, trigger.Value, dir);

        // Forming candle must never confirm.
        if (ctx.LatestCompleted1mClose is null && ctx.Last is not null)
            triggerMet = false;

        var mesDisagree = ctx.ConfirmationAgreement == ConfirmationAgreement.Disagrees;
        if (mesDisagree) rejections.Add("MES confirmation disagrees.");

        var conditions = new List<OpportunityCondition>
        {
            PatternHelpers.Cond("d15", "15m directional structure", trendOk, detail: ctx.Direction15m.ToString()),
            PatternHelpers.Cond("d5", "5m directional structure supportive", midOk, detail: ctx.Direction5m.ToString()),
            PatternHelpers.Cond("eff", "Trend efficiency above threshold",
                ctx.TrendEfficiency15m is not null && effOk,
                unavailable: ctx.TrendEfficiency15m is null),
            PatternHelpers.Cond("vwap-side", isLong ? "Price above VWAP" : "Price below VWAP",
                priceVsVwap, unavailable: ctx.Vwap is null || ctx.Last is null),
            PatternHelpers.Cond("pullback", "Pullback approaches VWAP / structure",
                nearVwap, unavailable: ctx.Atr5 is null),
            PatternHelpers.Cond("activity", "Activity not severely quiet", activityOk, required: false),
            PatternHelpers.Cond("mes", "MES agrees or unavailable",
                ctx.ConfirmationAgreement is ConfirmationAgreement.Agrees or ConfirmationAgreement.Unavailable or ConfirmationAgreement.Mixed,
                unavailable: ctx.ConfirmationAgreement == ConfirmationAgreement.Unavailable),
            PatternHelpers.Cond("trigger", "Completed 1m close beyond trigger",
                triggerMet, unavailable: ctx.LatestCompleted1mClose is null)
        };

        var trendScore = trendOk && midOk ? cfg.ScoreTrend : trendOk ? cfg.ScoreTrend / 2 : 0;
        var locScore = priceVsVwap && nearVwap ? cfg.ScoreLocation : priceVsVwap ? cfg.ScoreLocation / 2 : 0;
        var structScore = nearVwap ? cfg.ScoreStructure * 9 / 10 : cfg.ScoreStructure / 3;
        var confScore = triggerMet ? cfg.ScoreConfirmation : 0;
        var score = OpportunityScoring.Build(cfg, trendScore, locScore, structScore, confScore,
            PatternHelpers.VolumeScore(ctx, cfg), PatternHelpers.MesScore(ctx, cfg, dir));

        OpportunityLevels? levels = null;
        if (trigger is not null && ctx.Atr5 is > 0)
        {
            var stopBuf = OpportunityFeatures.BufferPoints(ctx, cfg.StopBufferTicks);
            var stop = isLong
                ? (swing ?? trigger.Value - ctx.Atr5.Value) - stopBuf
                : (swing ?? trigger.Value + ctx.Atr5.Value) + stopBuf;
            var stopDistAtr = Math.Abs(trigger.Value - stop) / ctx.Atr5.Value;
            if (stopDistAtr < cfg.MinStopAtrMultiple || stopDistAtr > cfg.MaxStopAtrMultiple)
                rejections.Add("Stop distance outside ATR bounds.");
            levels = PatternHelpers.BuildLevels(dir, trigger.Value, stop, cfg, ctx,
                OpportunityFeatures.PrimariesStale(ctx));
        }

        var explanation = ExplanationBuilder.TrendPullback(ctx, dir, triggerMet, trigger);
        return PatternHelpers.Finalize(
            OpportunityPatternId.TrendPullbackContinuation, dir, ctx, conditions, score, levels,
            hard, rejections, triggerMet, trendOk || nearVwap, explanation,
            isLong ? "Close below pullback swing / stop reference" : "Close above pullback swing / stop reference",
            ["Structure observed", triggerMet ? "1m confirmation closed" : "Awaiting completed 1m confirmation"]);
    }

    private static OpportunityCandidate VwapReclaim(
        OpportunityEvaluationContext ctx, OpportunityDirection dir, List<string> hard)
    {
        var cfg = ctx.Config;
        var rejections = new List<string>();
        var isLong = dir == OpportunityDirection.Long;
        var crossingsOk = ctx.VwapCrossings is >= 1;
        var sideOk = ctx.Last is not null && ctx.Vwap is not null
            && (isLong ? ctx.Last >= ctx.Vwap : ctx.Last <= ctx.Vwap);
        var notStrongAgainst = isLong
            ? ctx.Direction5m is not MarketDirectionObservation.Downward
            : ctx.Direction5m is not MarketDirectionObservation.Upward;
        var closeOk = ctx.LatestCompleted1mClose is not null && ctx.Vwap is not null
            && (isLong
                ? ctx.LatestCompleted1mClose > ctx.Vwap
                : ctx.LatestCompleted1mClose < ctx.Vwap);
        var trigger = ctx.Vwap;
        var triggerMet = closeOk && sideOk && crossingsOk;
        if (ctx.VwapCrossings is 0 or null && sideOk)
            rejections.Clear(); // not rejected yet — still building

        if (ctx.ConfirmationAgreement == ConfirmationAgreement.Disagrees)
            rejections.Add("MES strongly disagrees with reclaim direction.");

        var conditions = new List<OpportunityCondition>
        {
            PatternHelpers.Cond("crossings", "Meaningful VWAP crossings observed",
                crossingsOk, unavailable: ctx.VwapCrossings is null),
            PatternHelpers.Cond("side", isLong ? "Price on reclaim side of VWAP" : "Price on reject side of VWAP",
                sideOk, unavailable: ctx.Vwap is null),
            PatternHelpers.Cond("mid", "5m not strongly opposing", notStrongAgainst),
            PatternHelpers.Cond("close", "Completed bar closed beyond VWAP",
                closeOk, unavailable: ctx.LatestCompleted1mClose is null),
            PatternHelpers.Cond("mes", "MES does not strongly disagree",
                ctx.ConfirmationAgreement != ConfirmationAgreement.Disagrees)
        };

        var score = OpportunityScoring.Build(cfg,
            notStrongAgainst ? cfg.ScoreTrend * 3 / 4 : 0,
            sideOk ? cfg.ScoreLocation : 0,
            crossingsOk ? cfg.ScoreStructure : cfg.ScoreStructure / 4,
            triggerMet ? cfg.ScoreConfirmation : 0,
            PatternHelpers.VolumeScore(ctx, cfg),
            PatternHelpers.MesScore(ctx, cfg, dir));

        OpportunityLevels? levels = null;
        if (trigger is not null && ctx.Atr5 is > 0)
        {
            var stop = isLong ? trigger.Value - ctx.Atr5.Value : trigger.Value + ctx.Atr5.Value;
            levels = PatternHelpers.BuildLevels(dir, trigger.Value, stop, cfg, ctx,
                OpportunityFeatures.PrimariesStale(ctx));
        }

        return PatternHelpers.Finalize(
            OpportunityPatternId.VwapReclaim, dir, ctx, conditions, score, levels, hard, rejections,
            triggerMet, sideOk || crossingsOk,
            ExplanationBuilder.VwapReclaim(ctx, dir, triggerMet),
            "Decisive completed close back through VWAP");
    }

    private static OpportunityCandidate VwapRejection(
        OpportunityEvaluationContext ctx, OpportunityDirection dir, List<string> hard)
    {
        var cfg = ctx.Config;
        var rejections = new List<string>();
        var isLong = dir == OpportunityDirection.Long;
        var biasOk = isLong
            ? ctx.Direction15m is MarketDirectionObservation.Upward or MarketDirectionObservation.Unclear
            : ctx.Direction15m is MarketDirectionObservation.Downward or MarketDirectionObservation.Unclear;
        var approach = ctx.Last is not null && ctx.Vwap is not null && ctx.Atr5 is > 0
            && Math.Abs(ctx.Last.Value - ctx.Vwap.Value) / ctx.Atr5.Value <= cfg.VwapApproachAtr;
        var failedThrough = ctx.LatestCompleted1mClose is not null && ctx.Vwap is not null
            && (isLong
                ? ctx.LatestCompleted1mClose >= ctx.Vwap
                : ctx.LatestCompleted1mClose <= ctx.Vwap);
        var response = ctx.LatestCompleted1mClose is not null && ctx.Vwap is not null
            && (isLong
                ? ctx.LatestCompleted1mClose > ctx.Vwap
                : ctx.LatestCompleted1mClose < ctx.Vwap);
        var triggerMet = biasOk && approach && failedThrough && response
            && ctx.LatestCompleted1mClose is not null;

        var conditions = new List<OpportunityCondition>
        {
            PatternHelpers.Cond("bias", "Broader direction supportive", biasOk),
            PatternHelpers.Cond("approach", "Pullback approaches VWAP", approach, unavailable: ctx.Vwap is null),
            PatternHelpers.Cond("hold", "No decisive close through VWAP", failedThrough, unavailable: ctx.LatestCompleted1mClose is null),
            PatternHelpers.Cond("response", "Completed 1m response away from VWAP", response, unavailable: ctx.LatestCompleted1mClose is null)
        };

        var score = OpportunityScoring.Build(cfg,
            biasOk ? cfg.ScoreTrend : 0,
            approach ? cfg.ScoreLocation : 0,
            failedThrough ? cfg.ScoreStructure : 0,
            triggerMet ? cfg.ScoreConfirmation : 0,
            PatternHelpers.VolumeScore(ctx, cfg),
            PatternHelpers.MesScore(ctx, cfg, dir));

        OpportunityLevels? levels = null;
        if (ctx.Vwap is not null && ctx.Atr5 is > 0)
        {
            var trigger = ctx.LatestCompleted1mClose ?? ctx.Vwap.Value;
            var stop = isLong ? ctx.Vwap.Value - ctx.Atr5.Value * 0.5m : ctx.Vwap.Value + ctx.Atr5.Value * 0.5m;
            levels = PatternHelpers.BuildLevels(dir, trigger, stop, cfg, ctx, OpportunityFeatures.PrimariesStale(ctx));
        }

        return PatternHelpers.Finalize(
            OpportunityPatternId.VwapRejection, dir, ctx, conditions, score, levels, hard, rejections,
            triggerMet, biasOk && approach,
            ExplanationBuilder.VwapRejection(ctx, dir, triggerMet),
            "Completed close through VWAP against the rejection");
    }

    private static OpportunityCandidate RangeBreakout(
        OpportunityEvaluationContext ctx, OpportunityDirection dir, List<string> hard)
    {
        var cfg = ctx.Config;
        var rejections = new List<string>();
        var isLong = dir == OpportunityDirection.Long;
        var hasRange = ctx.RangeHigh5m is not null && ctx.RangeLow5m is not null
            && ctx.RangeHigh5m > ctx.RangeLow5m;
        var breakout = hasRange && ctx.LatestCompleted1mClose is not null
            && (isLong
                ? ctx.LatestCompleted1mClose > ctx.RangeHigh5m
                : ctx.LatestCompleted1mClose < ctx.RangeLow5m);
        var level = isLong ? ctx.RangeHigh5m : ctx.RangeLow5m;
        var retest = hasRange && ctx.Last is not null && level is not null && ctx.Atr5 is > 0
            && Math.Abs(ctx.Last.Value - level.Value) / ctx.Atr5.Value <= cfg.VwapApproachAtr;
        var hold = hasRange && ctx.LatestCompleted1mClose is not null && level is not null
            && (isLong
                ? ctx.LatestCompleted1mClose >= level
                : ctx.LatestCompleted1mClose <= level);
        var activityOk = ctx.Activity is MarketActivityObservation.Normal or MarketActivityObservation.VeryActive
            || ctx.RelativeVolume is >= 1.0m;
        var extensionOk = true;
        if (hasRange && ctx.Last is not null && level is not null && ctx.Atr5 is > 0)
        {
            var ext = Math.Abs(ctx.Last.Value - level.Value) / ctx.Atr5.Value;
            if (ext > cfg.MaxBreakoutExtensionAtr)
            {
                extensionOk = false;
                rejections.Add("Breakout already excessively extended.");
            }
        }

        // ReadyCandidate requires retest + hold — not initial breakout alone.
        var triggerMet = breakout && retest && hold && activityOk && extensionOk;

        var conditions = new List<OpportunityCondition>
        {
            PatternHelpers.Cond("range", "Range high/low established", hasRange, unavailable: !hasRange),
            PatternHelpers.Cond("breakout", "Breakout close beyond range", breakout, unavailable: ctx.LatestCompleted1mClose is null),
            PatternHelpers.Cond("retest", "Price retesting breakout level", retest),
            PatternHelpers.Cond("hold", "Completed 1m holds beyond range level", hold, unavailable: ctx.LatestCompleted1mClose is null),
            PatternHelpers.Cond("vol", "Activity/volume improves", activityOk, required: false),
            PatternHelpers.Cond("ext", "Not excessively extended", extensionOk)
        };

        var score = OpportunityScoring.Build(cfg,
            breakout ? cfg.ScoreTrend * 3 / 4 : 0,
            retest ? cfg.ScoreLocation : 0,
            hasRange ? cfg.ScoreStructure : 0,
            triggerMet ? cfg.ScoreConfirmation : hold ? cfg.ScoreConfirmation / 2 : 0,
            PatternHelpers.VolumeScore(ctx, cfg),
            PatternHelpers.MesScore(ctx, cfg, dir));

        OpportunityLevels? levels = null;
        if (level is not null && ctx.Atr5 is > 0)
        {
            var trigger = level.Value;
            var stopBuf = OpportunityFeatures.BufferPoints(ctx, cfg.StopBufferTicks);
            // ATR-capped stop relative to breakout level — not full range width.
            var stop = isLong
                ? trigger - ctx.Atr5.Value - stopBuf
                : trigger + ctx.Atr5.Value + stopBuf;
            var stopDistAtr = Math.Abs(trigger - stop) / ctx.Atr5.Value;
            if (stopDistAtr < cfg.MinStopAtrMultiple || stopDistAtr > cfg.MaxStopAtrMultiple)
                rejections.Add("Rejected: stop distance outside ATR bounds.");
            levels = PatternHelpers.BuildLevels(dir, trigger, stop, cfg, ctx, OpportunityFeatures.PrimariesStale(ctx));
        }

        return PatternHelpers.Finalize(
            OpportunityPatternId.RangeBreakoutRetest, dir, ctx, conditions, score, levels, hard, rejections,
            triggerMet, hasRange || breakout,
            ExplanationBuilder.RangeBreakout(ctx, dir, triggerMet, breakout),
            "Completed close back inside the prior range");
    }

    private static OpportunityCandidate FailedBreakout(
        OpportunityEvaluationContext ctx, OpportunityDirection dir, List<string> hard)
    {
        var cfg = ctx.Config;
        var rejections = new List<string>();
        var isLong = dir == OpportunityDirection.Long;
        // Long failed-break: broke below range/swing low then reclaimed.
        var level = isLong ? ctx.RangeLow5m ?? ctx.SwingLow5m : ctx.RangeHigh5m ?? ctx.SwingHigh5m;
        var broke = level is not null && ctx.LatestCompleted1mLow is not null && ctx.LatestCompleted1mHigh is not null
            && (isLong ? ctx.LatestCompleted1mLow < level : ctx.LatestCompleted1mHigh > level);
        var reclaim = level is not null && ctx.LatestCompleted1mClose is not null
            && (isLong ? ctx.LatestCompleted1mClose > level : ctx.LatestCompleted1mClose < level);
        var triggerMet = broke && reclaim;
        if (ctx.ConfirmationAgreement == ConfirmationAgreement.Disagrees)
            rejections.Add("MES disagrees with failed-breakout reclaim.");

        var conditions = new List<OpportunityCondition>
        {
            PatternHelpers.Cond("level", "Range/swing level defined", level is not null, unavailable: level is null),
            PatternHelpers.Cond("break", "Break beyond level observed", broke, unavailable: ctx.LatestCompleted1mLow is null),
            PatternHelpers.Cond("reclaim", "Completed bar reclaims level", reclaim, unavailable: ctx.LatestCompleted1mClose is null),
            PatternHelpers.Cond("mes", "MES does not disagree", ctx.ConfirmationAgreement != ConfirmationAgreement.Disagrees)
        };

        var score = OpportunityScoring.Build(cfg,
            broke ? cfg.ScoreTrend / 2 : 0,
            reclaim ? cfg.ScoreLocation : 0,
            level is not null ? cfg.ScoreStructure : 0,
            triggerMet ? cfg.ScoreConfirmation : 0,
            PatternHelpers.VolumeScore(ctx, cfg),
            PatternHelpers.MesScore(ctx, cfg, dir));

        OpportunityLevels? levels = null;
        if (level is not null && ctx.Atr5 is > 0)
        {
            var failedExtreme = isLong
                ? (ctx.LatestCompleted1mLow ?? level.Value - ctx.Atr5.Value)
                : (ctx.LatestCompleted1mHigh ?? level.Value + ctx.Atr5.Value);
            levels = PatternHelpers.BuildLevels(dir, level.Value, failedExtreme, cfg, ctx,
                OpportunityFeatures.PrimariesStale(ctx));
        }

        return PatternHelpers.Finalize(
            OpportunityPatternId.FailedBreakoutReversal, dir, ctx, conditions, score, levels, hard, rejections,
            triggerMet, broke || reclaim,
            ExplanationBuilder.FailedBreakout(ctx, dir, triggerMet),
            "Failed-break extreme is traded through again");
    }

    private static OpportunityCandidate Compression(
        OpportunityEvaluationContext ctx, OpportunityDirection dir, List<string> hard)
    {
        var cfg = ctx.Config;
        var rejections = new List<string>();
        var isLong = dir == OpportunityDirection.Long;
        var compressed = ctx.Atr1 is not null && ctx.Atr5 is not null && ctx.Atr5 > 0
            && ctx.Atr1 / ctx.Atr5 <= cfg.CompressionAtrRatio;
        var boundary = isLong ? ctx.RangeHigh5m ?? ctx.SwingHigh5m : ctx.RangeLow5m ?? ctx.SwingLow5m;
        var expansion = boundary is not null && ctx.LatestCompleted1mClose is not null
            && (isLong ? ctx.LatestCompleted1mClose > boundary : ctx.LatestCompleted1mClose < boundary);
        var activityOk = ctx.Activity is not MarketActivityObservation.Quiet;
        var extensionOk = true;
        if (boundary is not null && ctx.Last is not null && ctx.Atr5 is > 0)
        {
            var ext = Math.Abs(ctx.Last.Value - boundary.Value) / ctx.Atr5.Value;
            if (ext > cfg.MaxBreakoutExtensionAtr)
            {
                extensionOk = false;
                rejections.Add("Expansion already excessively extended.");
            }
        }
        var triggerMet = compressed && expansion && activityOk && extensionOk;

        var conditions = new List<OpportunityCondition>
        {
            PatternHelpers.Cond("comp", "ATR compression detected",
                compressed, unavailable: ctx.Atr1 is null || ctx.Atr5 is null),
            PatternHelpers.Cond("bound", "Compression boundary defined", boundary is not null, unavailable: boundary is null),
            PatternHelpers.Cond("exp", "Expansion close beyond boundary", expansion, unavailable: ctx.LatestCompleted1mClose is null),
            PatternHelpers.Cond("vol", "Activity improves", activityOk, required: false),
            PatternHelpers.Cond("ext", "Not excessively extended", extensionOk)
        };

        var score = OpportunityScoring.Build(cfg,
            compressed ? cfg.ScoreTrend / 2 : 0,
            expansion ? cfg.ScoreLocation : 0,
            compressed ? cfg.ScoreStructure : 0,
            triggerMet ? cfg.ScoreConfirmation : 0,
            PatternHelpers.VolumeScore(ctx, cfg),
            PatternHelpers.MesScore(ctx, cfg, dir));

        OpportunityLevels? levels = null;
        if (boundary is not null && ctx.Atr5 is > 0)
        {
            // Stop near the boundary + ATR buffer — never the far side of a 20-bar range.
            var stopBuf = OpportunityFeatures.BufferPoints(ctx, cfg.StopBufferTicks);
            var stop = isLong
                ? boundary.Value - ctx.Atr5.Value - stopBuf
                : boundary.Value + ctx.Atr5.Value + stopBuf;
            var stopDistAtr = Math.Abs(boundary.Value - stop) / ctx.Atr5.Value;
            if (stopDistAtr < cfg.MinStopAtrMultiple || stopDistAtr > cfg.MaxStopAtrMultiple)
                rejections.Add("Rejected: stop distance outside ATR bounds.");
            levels = PatternHelpers.BuildLevels(dir, boundary.Value, stop, cfg, ctx,
                OpportunityFeatures.PrimariesStale(ctx));
        }

        return PatternHelpers.Finalize(
            OpportunityPatternId.CompressionExpansion, dir, ctx, conditions, score, levels, hard, rejections,
            triggerMet, compressed,
            ExplanationBuilder.Compression(ctx, dir, triggerMet),
            "Price closes back inside the compression boundary");
    }
}
