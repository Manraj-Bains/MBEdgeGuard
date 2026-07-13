// MB EdgeGuard shared models for NinjaTrader (.NET Framework 4.8 compatible)
// Manual compile inside NinjaTrader. Deterministic helpers mirrored for AddOn/Strategy use.
//
// TIMESTAMP CONVENTION (NinjaTrader minute BarsRequest):
//   Bars.GetTime(i) returns the chart/data-box close timestamp (bar END), not open.
//   StartUtc = EndUtc − periodMinutes. A bar is completed only when
//   EndUtc <= effectiveMarketTimeUtc. Never treat Count-1 alone as completion.

#region Using declarations
using System;
using System.Collections.Generic;
#endregion

namespace NinjaTrader.NinjaScript.AddOns.MBEdgeGuard
{
	public enum EgSeriesHealth
	{
		NotConfigured,
		Loading,
		Healthy,
		Stale,
		Missing,
		Error,
		Stopped
	}

	public sealed class EgOhlcvBar
	{
		public DateTime StartUtc;
		public DateTime EndUtc;
		public double Open;
		public double High;
		public double Low;
		public double Close;
		public long Volume;
		public bool IsComplete;
	}

	public static class EgAnalyticsVersions
	{
		public const string AnalyticsVersion = "analytics-1.1.0";
		public const string StrategyVersion = "strategy-tcp-1.0.0";
		public const string StrategyFamily = "trend-continuation-pullback";
		/// <summary>Documented NT GetTime convention for minute BarsRequest.</summary>
		public const string BarsTimestampConvention = "CloseTime";
	}

	/// <summary>
	/// Interval helpers shared conceptually with EdgeGuard.Analytics.BarIntervalSemantics.
	/// </summary>
	public static class EgBarIntervalSemantics
	{
		public static DateTime NormalizeToUtc(DateTime value)
		{
			if (value.Kind == DateTimeKind.Utc)
				return value;
			if (value.Kind == DateTimeKind.Local)
				return value.ToUniversalTime();
			return DateTime.SpecifyKind(value, DateTimeKind.Local).ToUniversalTime();
		}

		/// <summary>NT GetTime is close/end. Start = End − minutes.</summary>
		public static void IntervalFromCloseTime(DateTime sourceLocalOrUnspecified, int periodMinutes, out DateTime startUtc, out DateTime endUtc)
		{
			endUtc = NormalizeToUtc(sourceLocalOrUnspecified);
			startUtc = endUtc.AddMinutes(-Math.Max(1, periodMinutes));
		}

		public static bool IsCompleted(DateTime endUtc, DateTime effectiveMarketTimeUtc)
		{
			return effectiveMarketTimeUtc >= endUtc;
		}
	}

	/// <summary>
	/// Bounded completed-bar store with a separate currentFormingBar slot.
	/// Overnight/weekend gaps are diagnostics only — they must not permanently mark Missing.
	/// </summary>
	public sealed class EgBarSeriesBuffer
	{
		private readonly int _capacity;
		private readonly List<EgOhlcvBar> _bars = new List<EgOhlcvBar>();
		private readonly int _minimumBarsForHealthy;
		private readonly int _periodMinutes;

		public EgBarSeriesBuffer(int capacity)
			: this(capacity, 20, 1)
		{
		}

		public EgBarSeriesBuffer(int capacity, int minimumBarsForHealthy)
			: this(capacity, minimumBarsForHealthy, 1)
		{
		}

		public EgBarSeriesBuffer(int capacity, int minimumBarsForHealthy, int periodMinutes)
		{
			_capacity = capacity < 100 ? 100 : capacity;
			_minimumBarsForHealthy = minimumBarsForHealthy < 2 ? 2 : minimumBarsForHealthy;
			_periodMinutes = periodMinutes < 1 ? 1 : periodMinutes;
		}

		public IList<EgOhlcvBar> Bars { get { return _bars; } }
		public EgOhlcvBar CurrentFormingBar;
		public EgSeriesHealth Health = EgSeriesHealth.Loading;
		public string LastError;
		public string LastGapWarning;
		public int GapCount;
		public int BarsLoaded { get { return _bars.Count; } }
		public int MinimumBarsRequired { get { return _minimumBarsForHealthy; } }
		public int PeriodMinutes { get { return _periodMinutes; } }
		public DateTime? FirstBarUtc;
		public DateTime? LatestCompletedBarUtc;
		public DateTime? CurrentFormingStartUtc;
		public DateTime? CurrentFormingEndUtc;
		public DateTime? LatestRealtimeUpdateUtc;
		public DateTime? EffectiveMarketTimeUtc;
		public bool BootstrapCompleted;

		/// <summary>
		/// Ingest a normalized bar. Completed bars require EndUtc &lt;= effectiveMarketTimeUtc.
		/// Forming bars update CurrentFormingBar only — never completed analytics.
		/// Returns true when a new completed bar was appended.
		/// </summary>
		public bool Ingest(EgOhlcvBar bar, DateTime effectiveMarketTimeUtc)
		{
			if (bar == null)
				return false;
			if (Health == EgSeriesHealth.Stopped || Health == EgSeriesHealth.NotConfigured)
				return false;

			effectiveMarketTimeUtc = EgBarIntervalSemantics.NormalizeToUtc(effectiveMarketTimeUtc);
			EffectiveMarketTimeUtc = effectiveMarketTimeUtc;
			LatestRealtimeUpdateUtc = effectiveMarketTimeUtc;

			bool complete = EgBarIntervalSemantics.IsCompleted(bar.EndUtc, effectiveMarketTimeUtc);
			bar.IsComplete = complete;

			if (!complete)
			{
				UpdateForming(bar);
				RefreshHealthAfterMutation();
				return false;
			}

			// Finalize prior forming if it belongs to an earlier interval.
			if (CurrentFormingBar != null)
			{
				if (CurrentFormingBar.EndUtc == bar.EndUtc)
					ClearForming();
				else if (EgBarIntervalSemantics.IsCompleted(CurrentFormingBar.EndUtc, effectiveMarketTimeUtc)
					&& CurrentFormingBar.EndUtc < bar.EndUtc)
				{
					EgOhlcvBar prior = CloneCompleted(CurrentFormingBar);
					ClearForming();
					TryAddCompleted(prior, effectiveMarketTimeUtc);
				}
			}

			return TryAddCompleted(bar, effectiveMarketTimeUtc);
		}

		public bool TryFinalizeForming(DateTime effectiveMarketTimeUtc)
		{
			if (CurrentFormingBar == null)
				return false;
			effectiveMarketTimeUtc = EgBarIntervalSemantics.NormalizeToUtc(effectiveMarketTimeUtc);
			if (!EgBarIntervalSemantics.IsCompleted(CurrentFormingBar.EndUtc, effectiveMarketTimeUtc))
				return false;
			EgOhlcvBar done = CloneCompleted(CurrentFormingBar);
			ClearForming();
			return TryAddCompleted(done, effectiveMarketTimeUtc);
		}

		public bool TryAddCompleted(EgOhlcvBar bar)
		{
			DateTime effective = EffectiveMarketTimeUtc ?? DateTime.UtcNow;
			return TryAddCompleted(bar, effective);
		}

		private bool TryAddCompleted(EgOhlcvBar bar, DateTime effectiveMarketTimeUtc)
		{
			if (bar == null || !bar.IsComplete)
				return false;
			if (Health == EgSeriesHealth.Stopped || Health == EgSeriesHealth.NotConfigured)
				return false;
			if (bar.EndUtc > effectiveMarketTimeUtc)
				return false;

			if (_bars.Count > 0)
			{
				EgOhlcvBar last = _bars[_bars.Count - 1];
				if (bar.EndUtc == last.EndUtc)
					return false;
				if (bar.EndUtc < last.EndUtc)
				{
					Health = EgSeriesHealth.Error;
					LastError = "out-of-order bar rejected";
					return false;
				}
				if (bar.EndUtc - last.EndUtc > TimeSpan.FromMinutes(Math.Max(30, _periodMinutes * 3)))
				{
					GapCount++;
					LastGapWarning = "data gap detected between completed bars (session/weekend gap is normal)";
				}
			}

			_bars.Add(bar);
			while (_bars.Count > _capacity)
				_bars.RemoveAt(0);

			if (FirstBarUtc == null)
				FirstBarUtc = bar.StartUtc;
			LatestCompletedBarUtc = bar.EndUtc;

			if (Health == EgSeriesHealth.Error)
				return true;

			RefreshHealthAfterMutation();
			return true;
		}

		private void UpdateForming(EgOhlcvBar bar)
		{
			if (CurrentFormingBar != null && CurrentFormingBar.EndUtc == bar.EndUtc)
			{
				CurrentFormingBar.High = Math.Max(CurrentFormingBar.High, bar.High);
				CurrentFormingBar.Low = Math.Min(CurrentFormingBar.Low, bar.Low);
				CurrentFormingBar.Close = bar.Close;
				CurrentFormingBar.Volume = bar.Volume;
				CurrentFormingBar.IsComplete = false;
			}
			else
			{
				if (CurrentFormingBar != null
					&& EgBarIntervalSemantics.IsCompleted(CurrentFormingBar.EndUtc, EffectiveMarketTimeUtc ?? DateTime.UtcNow))
				{
					EgOhlcvBar prior = CloneCompleted(CurrentFormingBar);
					ClearForming();
					TryAddCompleted(prior, EffectiveMarketTimeUtc ?? DateTime.UtcNow);
				}

				CurrentFormingBar = new EgOhlcvBar
				{
					StartUtc = bar.StartUtc,
					EndUtc = bar.EndUtc,
					Open = bar.Open,
					High = bar.High,
					Low = bar.Low,
					Close = bar.Close,
					Volume = bar.Volume,
					IsComplete = false
				};
			}

			CurrentFormingStartUtc = CurrentFormingBar.StartUtc;
			CurrentFormingEndUtc = CurrentFormingBar.EndUtc;
		}

		private void ClearForming()
		{
			CurrentFormingBar = null;
			CurrentFormingStartUtc = null;
			CurrentFormingEndUtc = null;
		}

		private static EgOhlcvBar CloneCompleted(EgOhlcvBar src)
		{
			return new EgOhlcvBar
			{
				StartUtc = src.StartUtc,
				EndUtc = src.EndUtc,
				Open = src.Open,
				High = src.High,
				Low = src.Low,
				Close = src.Close,
				Volume = src.Volume,
				IsComplete = true
			};
		}

		public void MarkLoading()
		{
			Health = EgSeriesHealth.Loading;
			LastError = null;
			BootstrapCompleted = false;
		}

		public void MarkBootstrapComplete()
		{
			BootstrapCompleted = true;
			RefreshHealthAfterMutation();
		}

		public void MarkError(string error)
		{
			Health = EgSeriesHealth.Error;
			LastError = error;
			BootstrapCompleted = true;
		}

		public void MarkMissing(string reason)
		{
			Health = EgSeriesHealth.Missing;
			LastError = reason;
			BootstrapCompleted = true;
		}

		public void MarkStopped()
		{
			Health = EgSeriesHealth.Stopped;
		}

		public void MarkStale(string reason)
		{
			if (Health == EgSeriesHealth.Healthy || Health == EgSeriesHealth.Stale)
			{
				Health = EgSeriesHealth.Stale;
				LastError = reason;
			}
		}

		public void NoteRealtimeUpdate(DateTime utc)
		{
			LatestRealtimeUpdateUtc = EgBarIntervalSemantics.NormalizeToUtc(utc);
			if (Health == EgSeriesHealth.Stale && _bars.Count >= _minimumBarsForHealthy)
			{
				Health = EgSeriesHealth.Healthy;
				LastError = null;
			}
		}

		public void Clear()
		{
			_bars.Clear();
			ClearForming();
			Health = EgSeriesHealth.Loading;
			LastError = null;
			LastGapWarning = null;
			GapCount = 0;
			FirstBarUtc = null;
			LatestCompletedBarUtc = null;
			LatestRealtimeUpdateUtc = null;
			EffectiveMarketTimeUtc = null;
			BootstrapCompleted = false;
		}

		private void RefreshHealthAfterMutation()
		{
			if (Health == EgSeriesHealth.Error || Health == EgSeriesHealth.Stopped || Health == EgSeriesHealth.NotConfigured)
				return;

			if (!BootstrapCompleted)
			{
				Health = EgSeriesHealth.Loading;
				return;
			}

			if (_bars.Count == 0)
			{
				Health = EgSeriesHealth.Missing;
				LastError = "no completed bars available after historical request";
				return;
			}

			if (_bars.Count < _minimumBarsForHealthy)
			{
				Health = EgSeriesHealth.Loading;
				LastError = "insufficient completed bars (" + _bars.Count + "/" + _minimumBarsForHealthy + ")";
				return;
			}

			Health = EgSeriesHealth.Healthy;
			if (LastError != null && LastError.StartsWith("insufficient completed bars", StringComparison.Ordinal))
				LastError = null;
		}
	}
}
