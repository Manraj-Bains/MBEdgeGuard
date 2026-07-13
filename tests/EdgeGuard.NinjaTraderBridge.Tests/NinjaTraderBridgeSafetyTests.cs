using System.Text.RegularExpressions;

namespace EdgeGuard.NinjaTraderBridge.Tests;

public class NinjaTraderBridgeSafetyTests
{
    private static readonly string BridgeSourcePath = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "ninjatrader", "MBEdgeGuardBridge.cs"));

    private static string ReadSource()
    {
        Assert.True(File.Exists(BridgeSourcePath), $"Missing bridge source at {BridgeSourcePath}");
        return File.ReadAllText(BridgeSourcePath);
    }

    private static string StripCommentsAndStrings(string source)
    {
        // Remove block comments, line comments, and string/char literals so documentation samples
        // and string messages cannot hide forbidden API calls.
        var withoutBlock = Regex.Replace(source, @"/\*.*?\*/", " ", RegexOptions.Singleline);
        var withoutLine = Regex.Replace(withoutBlock, @"//.*?$", " ", RegexOptions.Multiline);
        var withoutStrings = Regex.Replace(withoutLine, @"@?""(\\""|[^""])*""", "\"\"", RegexOptions.Singleline);
        withoutStrings = Regex.Replace(withoutStrings, @"'(\\.'|[^'])*'", "''");
        return withoutStrings;
    }

    [Fact]
    public void Source_uses_named_pipe_MBEdgeGuard_Live_v1()
    {
        var source = ReadSource();
        Assert.Contains("MBEdgeGuard.Live.v1", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Source_contains_explicit_cleanup_and_unsubscribe_logic()
    {
        var source = ReadSource();
        Assert.Contains("MarketData.Update -=", source, StringComparison.Ordinal);
        Assert.Contains("AccountItemUpdate -=", source, StringComparison.Ordinal);
        Assert.Contains("PositionUpdate -=", source, StringComparison.Ordinal);
        Assert.Contains("OrderUpdate -=", source, StringComparison.Ordinal);
        Assert.Contains("ExecutionUpdate -=", source, StringComparison.Ordinal);
        Assert.Contains("ConnectionStatusUpdate -=", source, StringComparison.Ordinal);
        Assert.Contains("State.Terminated", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Source_does_not_hard_code_permanent_futures_contract()
    {
        var code = StripCommentsAndStrings(ReadSource());
        // Placeholder text may appear in UI tooltips/comments; executable assignments to a fixed contract must not.
        Assert.DoesNotContain("InstrumentFullName = \"MNQ", code, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("GetInstrument(\"MNQ", code, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Source_does_not_hard_code_account_name()
    {
        var code = StripCommentsAndStrings(ReadSource());
        Assert.DoesNotContain("AccountName = \"Sim101\"", code, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("FindAccount(\"Sim101\")", code, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Source_contains_no_forbidden_order_action_calls()
    {
        var code = StripCommentsAndStrings(ReadSource());
        string[] forbidden =
        [
            "Account.Submit",
            "Account.Cancel",
            "Account.CancelAllOrders",
            "Account.Change",
            "Account.Flatten",
            "Account.CreateOrder",
            "StartAtmStrategy",
            "AtmStrategyCreate",
            "EnterLong",
            "EnterShort",
            "ExitLong",
            "ExitShort",
            "SubmitOrderUnmanaged"
        ];

        foreach (var token in forbidden)
        {
            Assert.DoesNotContain(token, code, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Source_declares_read_only_observation_intent()
    {
        var source = ReadSource();
        Assert.Contains("Observational only", source, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("cannot place, cancel, modify or flatten orders", source, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Source_uses_AccountSelector_and_SelectedAccount()
    {
        var source = ReadSource();
        Assert.Contains("AccountSelector", source, StringComparison.Ordinal);
        Assert.Contains("SelectedAccount", source, StringComparison.Ordinal);
        Assert.Contains("new AccountSelector", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Source_cleans_up_AccountSelector()
    {
        var source = ReadSource();
        Assert.Contains("CleanupSafely", source, StringComparison.Ordinal);
        Assert.Contains("_accountSelector.Cleanup()", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Source_does_not_use_manual_string_based_account_selection()
    {
        var code = StripCommentsAndStrings(ReadSource());
        Assert.DoesNotContain("ComboBox", code, StringComparison.Ordinal);
        Assert.DoesNotContain("SelectedItem.ToString", code, StringComparison.Ordinal);
        Assert.DoesNotContain("RefreshAccounts", code, StringComparison.Ordinal);
        Assert.DoesNotContain("Items.Add(name)", code, StringComparison.Ordinal);
        Assert.DoesNotContain("(Account)_accountBox", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Research_strategy_has_realtime_entry_guard_and_analyzer_warning()
    {
        var path = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "ninjatrader", "MBEdgeGuardResearchStrategy.cs"));
        Assert.True(File.Exists(path), path);
        var source = File.ReadAllText(path);
        Assert.Contains("ANALYZER-ONLY", source, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("State.Realtime", source, StringComparison.Ordinal);
        Assert.Contains("New entries are REFUSED", source, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Account.Submit", StripCommentsAndStrings(source), StringComparison.Ordinal);
    }

    [Fact]
    public void Analytics_and_models_files_exist_for_manual_compile()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "ninjatrader"));
        Assert.True(File.Exists(Path.Combine(root, "MBEdgeGuardModels.cs")));
        Assert.True(File.Exists(Path.Combine(root, "MBEdgeGuardAnalytics.cs")));
        Assert.True(File.Exists(Path.Combine(root, "MBEdgeGuardMultiTimeframe.cs")));
        Assert.True(File.Exists(Path.Combine(root, "MBEdgeGuardBridge.cs")));
        Assert.True(File.Exists(Path.Combine(root, "MBEdgeGuardResearchStrategy.cs")));
    }

    [Fact]
    public void Multi_timeframe_does_not_treat_session_gaps_as_permanent_missing()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "ninjatrader"));
        var models = File.ReadAllText(Path.Combine(root, "MBEdgeGuardModels.cs"));
        Assert.Contains("session/weekend gap is normal", models, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Health = EgSeriesHealth.Missing;\r\n\t\t\t\t\tLastError = \"data gap detected\"", models, StringComparison.Ordinal);
        Assert.Contains("MarkBootstrapComplete", models, StringComparison.Ordinal);
    }

    [Fact]
    public void Multi_timeframe_requests_use_TradingHours_and_Request_callback()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "ninjatrader"));
        var source = File.ReadAllText(Path.Combine(root, "MBEdgeGuardMultiTimeframe.cs"));
        Assert.Contains("TradingHours.Get", source, StringComparison.Ordinal);
        Assert.Contains("Request(new Action<BarsRequest, ErrorCode, string>", source, StringComparison.Ordinal);
        Assert.Contains("confirmation 1m series is", source, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Output.Process", source, StringComparison.Ordinal);
        Assert.Contains("primary1m", source, StringComparison.Ordinal);
        Assert.DoesNotContain("GetInstrument(\"MNQ", StripCommentsAndStrings(source), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("GetInstrument(\"MES", StripCommentsAndStrings(source), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Confirmation_agreement_unavailable_when_series_unhealthy()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "ninjatrader"));
        var analytics = File.ReadAllText(Path.Combine(root, "MBEdgeGuardAnalytics.cs"));
        var mtf = File.ReadAllText(Path.Combine(root, "MBEdgeGuardMultiTimeframe.cs"));
        Assert.Contains("return \"unavailable\"", analytics, StringComparison.Ordinal);
        Assert.Contains("return \"agrees\"", analytics, StringComparison.Ordinal);
        Assert.Contains("return \"disagrees\"", analytics, StringComparison.Ordinal);
        Assert.Contains("ConfirmationM1Health != EgSeriesHealth.Healthy", mtf, StringComparison.Ordinal);
    }

    [Fact]
    public void NinjaTrader_sources_only_reference_ErrorCode_NoError_as_enum_member()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "ninjatrader"));
        foreach (var file in Directory.GetFiles(root, "*.cs"))
        {
            var code = StripCommentsAndStrings(File.ReadAllText(file));
            var matches = Regex.Matches(code, @"\bErrorCode\.([A-Za-z_][A-Za-z0-9_]*)\b");
            foreach (Match match in matches)
            {
                var member = match.Groups[1].Value;
                Assert.True(
                    string.Equals(member, "NoError", StringComparison.Ordinal),
                    $"{Path.GetFileName(file)} uses unsupported ErrorCode.{member}. " +
                    "Only ErrorCode.NoError is allowed; use EdgeGuard diagnostic strings for internal failures.");
            }
        }
    }
}
