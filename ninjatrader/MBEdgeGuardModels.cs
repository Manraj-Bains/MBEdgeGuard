// MB EdgeGuard shared models for NinjaTrader (.NET Framework 4.8 compatible)
// Manual compile inside NinjaTrader. Deterministic helpers mirrored for AddOn/Strategy use.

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
		public const string AnalyticsVersion = "analytics-1.0.0";
		public const string StrategyVersion = "strategy-tcp-1.0.0";
		public const string StrategyFamily = "trend-continuation-pullback";
	}

	/// <summary>
	/// Bounded completed-bar store. Overnight/weekend gaps are recorded as diagnostics
	/// and must NOT permanently mark the series Missing — that previously broke ATR/VWAP
	/// after a successful historical BarsRequest bootstrap.
	/// </summary>
	public sealed class EgBarSeriesBuffer
	{
		private readonly int _capacity;
		private readonly List<EgOhlcvBar> _bars = new List<EgOhlcvBar>();
		private readonly int _minimumBarsForHealthy;

		public EgBarSeriesBuffer(int capacity)
			: this(capacity, 20)
		{
		}

		public EgBarSeriesBuffer(int capacity, int minimumBarsForHealthy)
		{
			_capacity = capacity < 100 ? 100 : capacity;
			_minimumBarsForHealthy = minimumBarsForHealthy < 2 ? 2 : minimumBarsForHealthy;
		}

		public IList<EgOhlcvBar> Bars { get { return _bars; } }
		public EgSeriesHealth Health = EgSeriesHealth.Loading;
		public string LastError;
		public string LastGapWarning;
		public int GapCount;
		public int BarsLoaded { get { return _bars.Count; } }
		public int MinimumBarsRequired { get { return _minimumBarsForHealthy; } }
		public DateTime? FirstBarUtc;
		public DateTime? LatestCompletedBarUtc;
		public DateTime? LatestRealtimeUpdateUtc;
		public bool BootstrapCompleted;

		public bool TryAddCompleted(EgOhlcvBar bar)
		{
			if (bar == null || !bar.IsComplete)
				return false;
			if (Health == EgSeriesHealth.Stopped || Health == EgSeriesHealth.NotConfigured)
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
				if (bar.EndUtc - last.EndUtc > TimeSpan.FromMinutes(30))
				{
					// Session/weekend gaps are normal for minute bars. Record, do not fail the series.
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
			LatestRealtimeUpdateUtc = utc;
			if (Health == EgSeriesHealth.Stale && _bars.Count >= _minimumBarsForHealthy)
			{
				Health = EgSeriesHealth.Healthy;
				LastError = null;
			}
		}

		public void Clear()
		{
			_bars.Clear();
			Health = EgSeriesHealth.Loading;
			LastError = null;
			LastGapWarning = null;
			GapCount = 0;
			FirstBarUtc = null;
			LatestCompletedBarUtc = null;
			LatestRealtimeUpdateUtc = null;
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
