namespace EdgeGuard.NewsCalendar;

public enum EventImpact
{
    Low,
    Medium,
    High
}

public sealed class EconomicEvent
{
    public DateTimeOffset EventUtc { get; init; }
    public string Title { get; init; } = string.Empty;
    public EventImpact Impact { get; init; }
    public string Currency { get; init; } = string.Empty;
    public string Source { get; init; } = string.Empty;
    public string SourceUrl { get; init; } = string.Empty;
    public DateTimeOffset ImportedAtUtc { get; init; }
    public string? Notes { get; init; }
}

public enum CalendarFreshness
{
    Missing,
    Stale,
    Fresh
}

public sealed class NewsProtectionSettings
{
    public int PreEventBlackoutMinutes { get; init; } = 15;
    public int PostEventBlackoutMinutes { get; init; } = 15;
    public HashSet<EventImpact> SelectedImpacts { get; init; } = new() { EventImpact.High, EventImpact.Medium };
    public HashSet<string> SelectedCurrencies { get; init; } = new(StringComparer.OrdinalIgnoreCase) { "USD" };
    public TimeSpan FreshnessThreshold { get; init; } = TimeSpan.FromDays(7);
    public bool RequireFreshCalendarForGuidance { get; init; } = true;
}

public sealed class NewsProtectionResult
{
    public EdgeGuard.Analytics.NewsProtectionStatus Status { get; init; }
    public string Explanation { get; init; } = string.Empty;
    public EconomicEvent? TriggeringEvent { get; init; }
}

public static class EconomicCalendar
{
    public static IReadOnlyList<EconomicEvent> ParseCsv(string csv, DateTimeOffset importedAtUtc)
    {
        var list = new List<EconomicEvent>();
        using var reader = new StringReader(csv);
        string? line;
        var headerSkipped = false;
        while ((line = reader.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith('#'))
                continue;
            if (!headerSkipped && line.Contains("timestamp", StringComparison.OrdinalIgnoreCase))
            {
                headerSkipped = true;
                continue;
            }

            var cols = SplitCsv(line);
            if (cols.Count < 4)
                continue;
            if (!DateTimeOffset.TryParse(cols[0], out var when))
                continue;
            if (!Enum.TryParse<EventImpact>(cols[2], ignoreCase: true, out var impact))
                continue;

            list.Add(new EconomicEvent
            {
                EventUtc = when.ToUniversalTime(),
                Title = cols[1],
                Impact = impact,
                Currency = cols[3],
                Source = cols.Count > 4 ? cols[4] : string.Empty,
                SourceUrl = cols.Count > 5 ? cols[5] : string.Empty,
                ImportedAtUtc = importedAtUtc,
                Notes = cols.Count > 6 ? cols[6] : null
            });
        }

        return list;
    }

    public static IReadOnlyList<EconomicEvent> ParseJson(string json, DateTimeOffset importedAtUtc)
    {
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != System.Text.Json.JsonValueKind.Array)
                return Array.Empty<EconomicEvent>();

            var list = new List<EconomicEvent>();
            foreach (var el in document.RootElement.EnumerateArray())
            {
                if (!el.TryGetProperty("timestampUtc", out var ts) &&
                    !el.TryGetProperty("eventUtc", out ts))
                    continue;
                if (!DateTimeOffset.TryParse(ts.GetString(), out var when))
                    continue;
                var title = el.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "";
                var impactRaw = el.TryGetProperty("impact", out var i) ? i.GetString() ?? "high" : "high";
                if (!Enum.TryParse<EventImpact>(impactRaw, ignoreCase: true, out var impact))
                    continue;
                var currency = el.TryGetProperty("currency", out var c) ? c.GetString() ?? "USD" : "USD";
                list.Add(new EconomicEvent
                {
                    EventUtc = when.ToUniversalTime(),
                    Title = title,
                    Impact = impact,
                    Currency = currency,
                    Source = el.TryGetProperty("source", out var s) ? s.GetString() ?? "" : "",
                    SourceUrl = el.TryGetProperty("sourceUrl", out var u) ? u.GetString() ?? "" : "",
                    ImportedAtUtc = importedAtUtc,
                    Notes = el.TryGetProperty("notes", out var n) ? n.GetString() : null
                });
            }

            return list;
        }
        catch
        {
            return Array.Empty<EconomicEvent>();
        }
    }

    public static CalendarFreshness Freshness(IReadOnlyList<EconomicEvent> events, DateTimeOffset nowUtc, TimeSpan threshold)
    {
        if (events.Count == 0)
            return CalendarFreshness.Missing;
        var newestImport = events.Max(e => e.ImportedAtUtc);
        return nowUtc - newestImport > threshold ? CalendarFreshness.Stale : CalendarFreshness.Fresh;
    }

    public static NewsProtectionResult Evaluate(
        IReadOnlyList<EconomicEvent> events,
        DateTimeOffset nowUtc,
        NewsProtectionSettings settings)
    {
        var freshness = Freshness(events, nowUtc, settings.FreshnessThreshold);
        if (freshness == CalendarFreshness.Missing)
        {
            return new NewsProtectionResult
            {
                Status = Analytics.NewsProtectionStatus.Unavailable,
                Explanation = "Economic-event protection is unavailable because no current calendar has been imported."
            };
        }

        if (freshness == CalendarFreshness.Stale)
        {
            return new NewsProtectionResult
            {
                Status = Analytics.NewsProtectionStatus.Stale,
                Explanation = "Economic-event calendar is stale. Import a current calendar before relying on news protection."
            };
        }

        foreach (var ev in events.OrderBy(e => e.EventUtc))
        {
            if (!settings.SelectedImpacts.Contains(ev.Impact))
                continue;
            if (!settings.SelectedCurrencies.Contains(ev.Currency))
                continue;

            var start = ev.EventUtc.AddMinutes(-settings.PreEventBlackoutMinutes);
            var end = ev.EventUtc.AddMinutes(settings.PostEventBlackoutMinutes);
            if (nowUtc >= start && nowUtc <= end)
            {
                return new NewsProtectionResult
                {
                    Status = Analytics.NewsProtectionStatus.Blocked,
                    Explanation = $"Blocked safety window around '{ev.Title}' ({ev.Impact}, {ev.Currency}).",
                    TriggeringEvent = ev
                };
            }
        }

        return new NewsProtectionResult
        {
            Status = Analytics.NewsProtectionStatus.Clear,
            Explanation = "No nearby selected-impact events within the configured blackout windows."
        };
    }

    private static List<string> SplitCsv(string line)
    {
        var result = new List<string>();
        var current = new System.Text.StringBuilder();
        var inQuotes = false;
        foreach (var ch in line)
        {
            if (ch == '"')
            {
                inQuotes = !inQuotes;
                continue;
            }

            if (ch == ',' && !inQuotes)
            {
                result.Add(current.ToString().Trim());
                current.Clear();
                continue;
            }

            current.Append(ch);
        }

        result.Add(current.ToString().Trim());
        return result;
    }
}
