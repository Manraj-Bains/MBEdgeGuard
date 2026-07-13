// ============================================================================
// MBEdgeGuardResearchStrategy — ANALYZER-ONLY research strategy
// ============================================================================
// WARNING: Do NOT enable this strategy on a live chart or live/funded account.
// It exists only for NinjaTrader Strategy Analyzer historical research.
// In State.Realtime it refuses to create new entries.
// Manual compile inside NinjaTrader is required. Not auto-installed.
// ============================================================================

#region Using declarations
using System;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Windows.Media;
using NinjaTrader.Cbi;
using NinjaTrader.Data;
using NinjaTrader.NinjaScript;
using NinjaTrader.NinjaScript.Strategies;
#endregion

namespace NinjaTrader.NinjaScript.Strategies
{
	public class MBEdgeGuardResearchStrategy : Strategy
	{
		private bool _realtimeEntryBlockedLogged;

		protected override void OnStateChange()
		{
			if (State == State.SetDefaults)
			{
				Description = @"ANALYZER-ONLY MB EdgeGuard research strategy. Do NOT enable on a live chart or account. Realtime new entries are refused.";
				Name = "MBEdgeGuardResearchStrategy";
				Calculate = Calculate.OnBarClose;
				// Closed-bar parity with the live bridge: OnBarClose only uses completed bars.
				// Live MTF uses CloseTime GetTime + EndUtc <= effectiveMarketTime (see EgBarIntervalSemantics).
				// Unavoidable difference: Analyzer primary series is chart bars; live uses BarsRequest multi-TF.
				EntriesPerDirection = 1;
				EntryHandling = EntryHandling.AllEntries;
				IsExitOnSessionCloseStrategy = true;
				ExitOnSessionCloseSeconds = 30;
				IsFillLimitOnTouch = false;
				MaximumBarsLookBack = MaximumBarsLookBack.TwoHundredFiftySix;
				OrderFillResolution = OrderFillResolution.Standard;
				Slippage = 1;
				StartBehavior = StartBehavior.WaitUntilFlat;
				TimeInForce = TimeInForce.Gtc;
				TraceOrders = false;
				RealtimeErrorHandling = RealtimeErrorHandling.StopCancelClose;
				StopTargetHandling = StopTargetHandling.PerEntryExecution;
				BarsRequiredToTrade = 20;
				IsInstantiatedOnEachOptimizationIteration = true;

				StrategyVersion = "strategy-tcp-1.0.0";
				MinTrendEfficiency15m = 0.55;
				PullbackMaxDistanceToVwapAtr = 0.75;
				MinConfirmationEfficiency5m = 0.40;
				RequireConfirmationAgreement = true;
				ExcludeLunch = true;
				TargetR = 1.5;
				MaxStopAtrMultiple = 1.25;
				AssumedSlippageTicks = 1;
				AssumedCommissionPerSide = 2.50;
				AllowLong = true;
				AllowShort = true;
				AnalyzerOnlyWarning = true;
			}
			else if (State == State.Configure)
			{
				// Intentionally minimal. Research parameters are exposed for Analyzer.
			}
			else if (State == State.Realtime)
			{
				if (!_realtimeEntryBlockedLogged)
				{
					_realtimeEntryBlockedLogged = true;
					Print("MBEdgeGuardResearchStrategy WARNING: State.Realtime detected. New entries are REFUSED. This strategy is ANALYZER-ONLY. Disable it on live charts/accounts.");
					Log("MBEdgeGuardResearchStrategy realtime entry guard active — ANALYZER-ONLY", LogLevel.Warning);
				}
			}
		}

		protected override void OnBarUpdate()
		{
			if (CurrentBar < BarsRequiredToTrade)
				return;

			// Absolute realtime entry guard.
			if (State == State.Realtime)
				return;

			if (!AnalyzerOnlyWarning)
				return;

			// Simplified historical primary-series pullback-to-VWAP proxy. It is
			// intentionally not a live signal and remains Analyzer-only.
			double atr = ATR(14)[0];
			if (atr <= 0)
				return;

			double efficiencyProxy = Math.Abs(Close[0] - Close[Math.Min(20, CurrentBar)]) / Math.Max(0.0001, atr * 20.0);
			if (efficiencyProxy < MinTrendEfficiency15m)
				return;
			double vwap = PrimarySeriesVwap(20);
			if (double.IsNaN(vwap) || Math.Abs(Close[0] - vwap) / atr > PullbackMaxDistanceToVwapAtr)
				return;

			if (AllowLong && Close[0] > vwap && Close[0] > Close[1] && Position.MarketPosition == MarketPosition.Flat)
			{
				EnterLong("EG_TCP_Long");
				SetStopLoss("EG_TCP_Long", CalculationMode.Price, Close[0] - atr * MaxStopAtrMultiple, false);
				SetProfitTarget("EG_TCP_Long", CalculationMode.Price, Close[0] + atr * MaxStopAtrMultiple * TargetR);
			}
			else if (AllowShort && Close[0] < vwap && Close[0] < Close[1] && Position.MarketPosition == MarketPosition.Flat)
			{
				EnterShort("EG_TCP_Short");
				SetStopLoss("EG_TCP_Short", CalculationMode.Price, Close[0] + atr * MaxStopAtrMultiple, false);
				SetProfitTarget("EG_TCP_Short", CalculationMode.Price, Close[0] - atr * MaxStopAtrMultiple * TargetR);
			}
		}

		private double PrimarySeriesVwap(int lookback)
		{
			if (CurrentBar < lookback)
				return double.NaN;
			double priceVolume = 0;
			double volume = 0;
			for (int i = 0; i < lookback; i++)
			{
				double typical = (High[i] + Low[i] + Close[i]) / 3.0;
				priceVolume += typical * Volume[i];
				volume += Volume[i];
			}
			return volume <= 0 ? double.NaN : priceVolume / volume;
		}

		#region Properties
		[NinjaScriptProperty]
		[Display(Name = "StrategyVersion", Order = 0, GroupName = "Research")]
		public string StrategyVersion { get; set; }

		[NinjaScriptProperty]
		[Range(0.1, 1.0)]
		[Display(Name = "MinTrendEfficiency15m", Order = 1, GroupName = "Research")]
		public double MinTrendEfficiency15m { get; set; }

		[NinjaScriptProperty]
		[Range(0.1, 3.0)]
		[Display(Name = "PullbackMaxDistanceToVwapAtr", Order = 2, GroupName = "Research")]
		public double PullbackMaxDistanceToVwapAtr { get; set; }

		[NinjaScriptProperty]
		[Range(0.1, 1.0)]
		[Display(Name = "MinConfirmationEfficiency5m", Order = 3, GroupName = "Research")]
		public double MinConfirmationEfficiency5m { get; set; }

		[NinjaScriptProperty]
		[Display(Name = "RequireConfirmationAgreement", Order = 4, GroupName = "Research")]
		public bool RequireConfirmationAgreement { get; set; }

		[NinjaScriptProperty]
		[Display(Name = "ExcludeLunch", Order = 5, GroupName = "Research")]
		public bool ExcludeLunch { get; set; }

		[NinjaScriptProperty]
		[Range(0.5, 5.0)]
		[Display(Name = "TargetR", Order = 6, GroupName = "Research")]
		public double TargetR { get; set; }

		[NinjaScriptProperty]
		[Range(0.25, 5.0)]
		[Display(Name = "MaxStopAtrMultiple", Order = 7, GroupName = "Research")]
		public double MaxStopAtrMultiple { get; set; }

		[NinjaScriptProperty]
		[Range(0, 10)]
		[Display(Name = "AssumedSlippageTicks", Order = 8, GroupName = "Research")]
		public double AssumedSlippageTicks { get; set; }

		[NinjaScriptProperty]
		[Range(0, 100)]
		[Display(Name = "AssumedCommissionPerSide", Order = 9, GroupName = "Research")]
		public double AssumedCommissionPerSide { get; set; }

		[NinjaScriptProperty]
		[Display(Name = "AllowLong", Order = 10, GroupName = "Research")]
		public bool AllowLong { get; set; }

		[NinjaScriptProperty]
		[Display(Name = "AllowShort", Order = 11, GroupName = "Research")]
		public bool AllowShort { get; set; }

		[NinjaScriptProperty]
		[Display(Name = "AnalyzerOnlyWarning", Description = "Must remain true. Strategy is Analyzer-only.", Order = 12, GroupName = "Safety")]
		public bool AnalyzerOnlyWarning { get; set; }
		#endregion
	}
}
