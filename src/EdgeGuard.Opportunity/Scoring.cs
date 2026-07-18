namespace EdgeGuard.Opportunity;

public static class OpportunityScoring
{
    public static OpportunityScoreBreakdown Build(
        OpportunityEngineConfig config,
        int trend,
        int location,
        int structure,
        int confirmation,
        int volume,
        int mes)
    {
        trend = Clamp(trend, config.ScoreTrend);
        location = Clamp(location, config.ScoreLocation);
        structure = Clamp(structure, config.ScoreStructure);
        confirmation = Clamp(confirmation, config.ScoreConfirmation);
        volume = Clamp(volume, config.ScoreVolume);
        mes = Clamp(mes, config.ScoreMes);

        var lines = new List<ScoreLine>
        {
            new() { Category = "Trend alignment", Earned = trend, Max = config.ScoreTrend },
            new() { Category = "Location quality", Earned = location, Max = config.ScoreLocation },
            new() { Category = "Pullback / structure", Earned = structure, Max = config.ScoreStructure },
            new() { Category = "Confirmation", Earned = confirmation, Max = config.ScoreConfirmation },
            new() { Category = "Volume/activity", Earned = volume, Max = config.ScoreVolume },
            new() { Category = "MES agreement", Earned = mes, Max = config.ScoreMes }
        };

        return new OpportunityScoreBreakdown
        {
            Lines = lines,
            Total = lines.Sum(l => l.Earned),
            MaxTotal = lines.Sum(l => l.Max),
            DisclaimerText = OpportunityScoreBreakdown.Disclaimer
        };
    }

    private static int Clamp(int value, int max) => Math.Max(0, Math.Min(max, value));
}
