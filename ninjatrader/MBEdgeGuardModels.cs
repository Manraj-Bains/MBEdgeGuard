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
		Loading,
		Healthy,
		Stale,
		Missing,
		Error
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

	public sealed class EgBarSeriesBuffer
	{
		private readonly int _capacity;
		private readonly List<EgOhlcvBar> _bars = new List<EgOhlcvBar>();

		public EgBarSeriesBuffer(int capacity)
		{
			_capacity = capacity < 100 ? 100 : capacity;
		}

		public IList<EgOhlcvBar> Bars { get { return _bars; } }
		public EgSeriesHealth Health = EgSeriesHealth.Loading;
		public string LastError;

		public bool TryAddCompleted(EgOhlcvBar bar)
		{
			if (bar == null || !bar.IsComplete)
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
					Health = EgSeriesHealth.Missing;
					LastError = "data gap detected";
				}
			}
			_bars.Add(bar);
			while (_bars.Count > _capacity)
				_bars.RemoveAt(0);
			if (Health != EgSeriesHealth.Missing && Health != EgSeriesHealth.Error)
				Health = EgSeriesHealth.Healthy;
			return true;
		}

		public void Clear()
		{
			_bars.Clear();
			Health = EgSeriesHealth.Loading;
			LastError = null;
		}
	}
}
