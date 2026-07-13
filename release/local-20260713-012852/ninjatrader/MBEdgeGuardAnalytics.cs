// MB EdgeGuard analytics helpers for NinjaTrader (.NET Framework 4.8)
// Bar-based VWAP and Wilder ATR. Not claimed as tick Order Flow VWAP.

#region Using declarations
using System;
using System.Collections.Generic;
#endregion

namespace NinjaTrader.NinjaScript.AddOns.MBEdgeGuard
{
	public static class MBEdgeGuardAnalytics
	{
		public static double? BarBasedVwap(IList<EgOhlcvBar> sessionBars)
		{
			if (sessionBars == null || sessionBars.Count == 0)
				return null;
			double pv = 0;
			long vol = 0;
			for (int i = 0; i < sessionBars.Count; i++)
			{
				EgOhlcvBar bar = sessionBars[i];
				if (!bar.IsComplete || bar.Volume <= 0)
					continue;
				double typical = (bar.High + bar.Low + bar.Close) / 3.0;
				pv += typical * bar.Volume;
				vol += bar.Volume;
			}
			if (vol <= 0)
				return null;
			return pv / vol;
		}

		public static double TrueRange(EgOhlcvBar current, EgOhlcvBar previous)
		{
			if (previous == null)
				return current.High - current.Low;
			double a = current.High - current.Low;
			double b = Math.Abs(current.High - previous.Close);
			double c = Math.Abs(current.Low - previous.Close);
			return Math.Max(a, Math.Max(b, c));
		}

		public static double? WilderAtr(IList<EgOhlcvBar> bars, int period)
		{
			if (bars == null || period < 1 || bars.Count < period)
				return null;
			List<double> trs = new List<double>();
			for (int i = 0; i < bars.Count; i++)
				trs.Add(TrueRange(bars[i], i == 0 ? null : bars[i - 1]));
			double atr = 0;
			for (int i = 0; i < period; i++)
				atr += trs[i];
			atr /= period;
			for (int i = period; i < trs.Count; i++)
				atr = ((atr * (period - 1)) + trs[i]) / period;
			return atr;
		}

		public static double? TrendEfficiency(IList<EgOhlcvBar> bars, int lookback)
		{
			if (bars == null || lookback < 2 || bars.Count < lookback)
				return null;
			int start = bars.Count - lookback;
			double net = Math.Abs(bars[bars.Count - 1].Close - bars[start].Open);
			double path = 0;
			for (int i = start + 1; i < bars.Count; i++)
				path += Math.Abs(bars[i].Close - bars[i - 1].Close);
			if (path <= 0)
				return 0;
			double value = net / path;
			if (value < 0) return 0;
			if (value > 1) return 1;
			return value;
		}

		public static IList<EgOhlcvBar> SessionBars(IList<EgOhlcvBar> bars, TimeZoneInfo sessionTimeZone)
		{
			List<EgOhlcvBar> result = new List<EgOhlcvBar>();
			if (bars == null || bars.Count == 0)
				return result;
			if (sessionTimeZone == null)
				sessionTimeZone = GetNewYorkTimeZone();

			DateTime latestSessionDate = TimeZoneInfo.ConvertTimeFromUtc(
				DateTime.SpecifyKind(bars[bars.Count - 1].EndUtc, DateTimeKind.Utc),
				sessionTimeZone).Date;
			for (int i = 0; i < bars.Count; i++)
			{
				DateTime local = TimeZoneInfo.ConvertTimeFromUtc(
					DateTime.SpecifyKind(bars[i].EndUtc, DateTimeKind.Utc),
					sessionTimeZone);
				if (local.Date == latestSessionDate)
					result.Add(bars[i]);
			}
			return result;
		}

		public static TimeZoneInfo GetNewYorkTimeZone()
		{
			try { return TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time"); }
			catch { return TimeZoneInfo.Utc; }
		}

		public static bool CrossedAboveVwap(IList<EgOhlcvBar> bars, double? vwap)
		{
			if (!vwap.HasValue || bars == null || bars.Count < 2)
				return false;
			int last = bars.Count - 1;
			return bars[last - 1].Close <= vwap.Value && bars[last].Close > vwap.Value;
		}

		public static bool CrossedBelowVwap(IList<EgOhlcvBar> bars, double? vwap)
		{
			if (!vwap.HasValue || bars == null || bars.Count < 2)
				return false;
			int last = bars.Count - 1;
			return bars[last - 1].Close >= vwap.Value && bars[last].Close < vwap.Value;
		}

		public static EgRangeMetrics RangeMetrics(IList<EgOhlcvBar> bars, int lookback)
		{
			EgRangeMetrics result = new EgRangeMetrics();
			if (bars == null || lookback < 1 || bars.Count < lookback)
				return result;
			int start = bars.Count - lookback;
			double high = bars[start].High;
			double low = bars[start].Low;
			long volume = 0;
			for (int i = start; i < bars.Count; i++)
			{
				high = Math.Max(high, bars[i].High);
				low = Math.Min(low, bars[i].Low);
				volume += Math.Max(0, bars[i].Volume);
			}
			result.High = high;
			result.Low = low;
			result.Range = high - low;
			result.TotalVolume = volume;
			return result;
		}

		public static int? CountVwapCrossings(IList<EgOhlcvBar> bars, double? vwap, int lookback)
		{
			if (!vwap.HasValue || bars == null || lookback < 2 || bars.Count < 2)
				return null;
			int start = Math.Max(1, bars.Count - lookback);
			int crossings = 0;
			int lastSign = 0;
			for (int i = start; i < bars.Count; i++)
			{
				double close = bars[i].Close;
				int sign = close > vwap.Value ? 1 : (close < vwap.Value ? -1 : 0);
				if (sign == 0)
					continue;
				if (lastSign != 0 && sign != lastSign)
					crossings++;
				lastSign = sign;
			}
			return crossings;
		}

		public static string ObserveDirection(IList<EgOhlcvBar> bars, double? vwap)
		{
			if (bars == null || bars.Count < 2)
				return "unavailable";
			double latest = bars[bars.Count - 1].Close;
			double prior = bars[bars.Count - 2].Close;
			if (vwap.HasValue)
			{
				if (latest > vwap.Value && latest >= prior) return "up";
				if (latest < vwap.Value && latest <= prior) return "down";
			}
			if (latest > prior) return "up";
			if (latest < prior) return "down";
			return "unclear";
		}

		public static string ObserveActivity(IList<EgOhlcvBar> bars, int lookback)
		{
			double? relative = RelativeVolume(bars, lookback);
			if (!relative.HasValue) return "unavailable";
			if (relative.Value >= 1.5) return "very_active";
			if (relative.Value <= 0.65) return "quiet";
			return "normal";
		}

		public static string ObserveSpeed(IList<EgOhlcvBar> bars, int lookback)
		{
			if (bars == null || lookback < 2 || bars.Count < lookback)
				return "unavailable";
			double? atr = WilderAtr(bars, 14);
			if (!atr.HasValue || atr.Value <= 0) return "unavailable";
			double move = Math.Abs(bars[bars.Count - 1].Close - bars[bars.Count - lookback].Close);
			if (move >= atr.Value * 1.5) return "fast";
			if (move <= atr.Value * 0.35) return "slow";
			return "normal";
		}

		public static string ObserveCondition(double? trendEfficiency, double? atr5, double? atr15)
		{
			if (!trendEfficiency.HasValue) return "unavailable";
			if (trendEfficiency.Value >= 0.55) return "trending";
			if (trendEfficiency.Value <= 0.25) return "ranging";
			return "unclear";
		}

		// Stub intentionally returns null until enough same-timeframe history exists.
		public static double? RelativeVolume(IList<EgOhlcvBar> bars, int lookback)
		{
			if (bars == null || lookback < 2 || bars.Count < lookback + 1)
				return null;
			long total = 0;
			for (int i = bars.Count - lookback - 1; i < bars.Count - 1; i++)
				total += Math.Max(0, bars[i].Volume);
			if (total <= 0) return null;
			return (double)Math.Max(0, bars[bars.Count - 1].Volume) / (total / (double)lookback);
		}

		public static EgImportantLevels ImportantLevels(IList<EgOhlcvBar> bars, double? vwap, int lookback)
		{
			EgImportantLevels result = new EgImportantLevels();
			result.Vwap = vwap;
			EgRangeMetrics range = RangeMetrics(bars, lookback);
			result.RangeHigh = range.High;
			result.RangeLow = range.Low;
			if (bars != null && bars.Count > 0)
			{
				result.LastClose = bars[bars.Count - 1].Close;
				result.PriorHigh = bars.Count > 1 ? bars[bars.Count - 2].High : null;
				result.PriorLow = bars.Count > 1 ? bars[bars.Count - 2].Low : null;
			}
			return result;
		}

		public static string ConfirmationAgreement(string primaryDirection, string confirmationDirection)
		{
			if (string.IsNullOrEmpty(primaryDirection) || string.IsNullOrEmpty(confirmationDirection))
				return "unavailable";
			if (primaryDirection == "unavailable" || confirmationDirection == "unavailable")
				return "unavailable";
			if (primaryDirection == "unclear" || confirmationDirection == "unclear"
				|| primaryDirection == "flat" || confirmationDirection == "flat")
				return "unavailable";
			if (primaryDirection == confirmationDirection && (primaryDirection == "up" || primaryDirection == "down"))
				return "agrees";
			if ((primaryDirection == "up" || primaryDirection == "down")
				&& (confirmationDirection == "up" || confirmationDirection == "down")
				&& primaryDirection != confirmationDirection)
				return "disagrees";
			return "unavailable";
		}
	}

	public sealed class EgRangeMetrics
	{
		public double? High;
		public double? Low;
		public double? Range;
		public long TotalVolume;
	}

	public sealed class EgImportantLevels
	{
		public double? Vwap;
		public double? RangeHigh;
		public double? RangeLow;
		public double? PriorHigh;
		public double? PriorLow;
		public double? LastClose;
	}
}
