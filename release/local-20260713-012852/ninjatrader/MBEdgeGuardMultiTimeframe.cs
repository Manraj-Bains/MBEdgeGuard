// MB EdgeGuard multi-timeframe BarsRequest infrastructure (.NET Framework 4.8).
// Observational only: requests bars and computes context; never sends orders.
//
// BarsRequest lifecycle (NT8 AddOn docs):
//   resolve Instrument → new BarsRequest → BarsPeriod → TradingHours → Update += → Request(callback)
//   → inspect ErrorCode → copy historical bars → real-time Update → Update -= / Dispose on Stop

#region Using declarations
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using NinjaTrader.Cbi;
using NinjaTrader.Data;
using NinjaTrader.NinjaScript;
#endregion

namespace NinjaTrader.NinjaScript.AddOns.MBEdgeGuard
{
	public sealed class EgSeriesDiagnostics
	{
		public string SeriesKey = string.Empty;
		public string InstrumentFullName = string.Empty;
		public string IntervalType = "Minute";
		public int IntervalValue;
		public string Health = "loading";
		public DateTime? RequestStartUtc;
		public DateTime? RequestCompletedUtc;
		public int BarsLoaded;
		public int MinimumBarsRequired = 20;
		public DateTime? FirstBarUtc;
		public DateTime? LatestBarUtc;
		public DateTime? LatestCompletedBarUtc;
		public DateTime? CurrentFormingStartUtc;
		public DateTime? CurrentFormingEndUtc;
		public DateTime? LatestRealtimeUpdateUtc;
		public DateTime? EffectiveMarketTimeUtc;
		public string CallbackErrorCode;
		public string CallbackErrorMessage;
		public string ProcessingError;
		public string StaleReason;
		public string GapWarning;
		public bool AnalyticsReady;
		public string BarsTimestampConvention = EgAnalyticsVersions.BarsTimestampConvention;
	}

	public sealed class EgMultiTimeframeSnapshot
	{
		public EgSeriesHealth M1Health = EgSeriesHealth.Loading;
		public EgSeriesHealth M5Health = EgSeriesHealth.Loading;
		public EgSeriesHealth M15Health = EgSeriesHealth.Loading;
		public EgSeriesHealth ConfirmationM1Health = EgSeriesHealth.NotConfigured;
		public EgSeriesHealth ConfirmationM5Health = EgSeriesHealth.NotConfigured;
		public double? Vwap;
		public double? Atr1;
		public double? Atr5;
		public double? Atr15;
		public double? TrendEfficiency;
		public int? VwapCrossings;
		public double? RelativeVolume;
		public string Direction = "unavailable";
		public string Activity = "unavailable";
		public string Speed = "unavailable";
		public string Condition = "unavailable";
		public string ConfirmationInstrument;
		public string ConfirmationAgreement = "unavailable";
		public string ConfirmationUnavailableReason;
		public DateTime? EffectiveMarketTimeUtc;
		public DateTime? AnalyticsCalculatedAtUtc;
		public string BarsTimestampConvention = EgAnalyticsVersions.BarsTimestampConvention;
		public string AnalyticsVersion = EgAnalyticsVersions.AnalyticsVersion;
		public bool ContextReady;
		public string ContextReadyReason;
		public string VwapUnavailableReason;
		public string Atr1UnavailableReason;
		public string Atr5UnavailableReason;
		public string Atr15UnavailableReason;
		public string TrendEfficiencyUnavailableReason;
		public string RelativeVolumeUnavailableReason;
		public string VwapCrossingsUnavailableReason;
		public List<EgSeriesDiagnostics> Series = new List<EgSeriesDiagnostics>();
		public List<string> DiagnosticsErrors = new List<string>();
	}

	/// <summary>
	/// Owns long-lived BarsRequest instances (never only locals). One SeriesRequest per key.
	/// </summary>
	public sealed class MultiTimeframeController : IDisposable
	{
		private readonly object _gate = new object();
		private readonly List<SeriesRequest> _requests = new List<SeriesRequest>();
		private Instrument _primary;
		private Instrument _confirmation;
		private bool _started;
		private bool _disposed;
		private int _contextUpdateQueued;
		private int _lookbackDays = 30;
		private string _lastLoggedErrorKey = string.Empty;
		private DateTime _lastLoggedErrorUtc = DateTime.MinValue;
		private DateTime? _marketDataTimeUtc;

		public event EventHandler ContextUpdated;

		/// <summary>
		/// Prefer Level 1 / market-data time over wall clock when classifying completed vs forming.
		/// </summary>
		public void NotifyMarketDataTime(DateTime marketDataTimeUtc)
		{
			_marketDataTimeUtc = EgBarIntervalSemantics.NormalizeToUtc(marketDataTimeUtc);
		}

		public int LookbackDays
		{
			get { return _lookbackDays; }
			set { _lookbackDays = Math.Max(1, Math.Min(90, value)); }
		}

		public void Start(Instrument primary, Instrument confirmation, int lookbackDays)
		{
			Stop();
			LookbackDays = lookbackDays;
			if (primary == null)
			{
				LogOnce("primary", "Start", "InvalidInstrument", "Primary instrument is null.");
				return;
			}

			List<SeriesRequest> requestsToStart;
			lock (_gate)
			{
				if (_disposed)
					return;
				_primary = primary;
				_confirmation = confirmation;
				_started = true;

				// Minute series: ATR(14) needs >=14 bars; use 20 as healthy minimum for stability.
				AddSeries(primary, 1, 20000, "primary1m", 20);
				AddSeries(primary, 5, 5000, "primary5m", 20);
				AddSeries(primary, 15, 2000, "primary15m", 20);
				if (confirmation != null)
				{
					AddSeries(confirmation, 1, 20000, "confirmation1m", 20);
					AddSeries(confirmation, 5, 5000, "confirmation5m", 20);
				}
				requestsToStart = new List<SeriesRequest>(_requests);
			}

			for (int i = 0; i < requestsToStart.Count; i++)
				RequestHistorical(requestsToStart[i]);

			QueueContextUpdate();
		}

		public void Stop()
		{
			lock (_gate)
			{
				_started = false;
				for (int i = 0; i < _requests.Count; i++)
					TeardownSeries(_requests[i]);
				_requests.Clear();
				_primary = null;
				_confirmation = null;
			}
		}

		public void Dispose()
		{
			lock (_gate)
			{
				if (_disposed)
					return;
				_disposed = true;
			}
			Stop();
			// Idempotent: second Dispose/Stop is safe.
			Stop();
		}

		private void TeardownSeries(SeriesRequest series)
		{
			if (series == null)
				return;
			try
			{
				if (series.UpdateHandlerAttached && series.Request != null)
					series.Request.Update -= OnBarsUpdate;
			}
			catch
			{
			}
			series.UpdateHandlerAttached = false;
			try
			{
				if (series.Request != null)
					series.Request.Dispose();
			}
			catch
			{
			}
			series.Request = null;
			if (series.Buffer != null)
				series.Buffer.MarkStopped();
		}

		private void AddSeries(Instrument instrument, int minutes, int capacity, string key, int minBars)
		{
			SeriesRequest series = new SeriesRequest();
			series.Key = key;
			series.Buffer = new EgBarSeriesBuffer(capacity, minBars, minutes);
			series.Buffer.MarkLoading();
			series.Minutes = minutes;
			series.Instrument = instrument;
			series.RequestStartUtc = DateTime.UtcNow;
			try
			{
				// Keep BarsRequest in the long-lived SeriesRequest field (not a temp local).
				BarsPeriod period = new BarsPeriod { BarsPeriodType = BarsPeriodType.Minute, Value = minutes };
				series.Request = new BarsRequest(
					instrument,
					DateTime.Now.AddDays(-LookbackDays),
					DateTime.Now);
				series.Request.BarsPeriod = period;
				try
				{
					TradingHours hours = TradingHours.Get("Default 24 x 7");
					if (hours != null)
						series.Request.TradingHours = hours;
				}
				catch (Exception thEx)
				{
					series.TradingHoursWarning = "TradingHours.Get failed: " + thEx.Message;
				}
				series.Request.Update += OnBarsUpdate;
				series.UpdateHandlerAttached = true;
			}
			catch (Exception ex)
			{
				series.Buffer.MarkError("BarsRequest creation failed: " + ex.Message);
				LogOnce(key, "create", "ProcessingError", ex.Message);
			}
			_requests.Add(series);
		}

		private void RequestHistorical(SeriesRequest series)
		{
			if (series == null || series.Request == null || series.Instrument == null)
			{
				if (series != null && series.Buffer != null)
					series.Buffer.MarkMissing("BarsRequest was not created");
				return;
			}

			try
			{
				// NT8 documented AddOn API — constructor alone does NOT fetch bars.
				series.Request.Request(new Action<BarsRequest, ErrorCode, string>((bars, errorCode, errorMessage) =>
				{
					OnHistoricalCallback(series, bars, errorCode, errorMessage);
				}));
			}
			catch (Exception ex)
			{
				series.Buffer.MarkError("BarsRequest.Request failed: " + ex.Message);
				LogOnce(series.Key, "request", "ProcessingError", ex.Message);
				QueueContextUpdate();
			}
		}

		private void OnHistoricalCallback(SeriesRequest series, BarsRequest bars, ErrorCode errorCode, string errorMessage)
		{
			lock (_gate)
			{
				if (!_started || series == null || series.Buffer == null)
					return;

				series.RequestCompletedUtc = DateTime.UtcNow;
				series.LastCallbackErrorCode = errorCode.ToString();
				series.LastCallbackErrorMessage = errorMessage;

				if (errorCode != ErrorCode.NoError)
				{
					string msg = string.IsNullOrEmpty(errorMessage)
						? "BarsRequest failed: " + errorCode.ToString()
						: errorMessage;
					series.Buffer.MarkError(msg);
					LogOnce(series.Key, "callback", errorCode.ToString(), msg);
					QueueContextUpdate();
					return;
				}

				try
				{
					CopyCompletedBars(series, true);
					series.Buffer.MarkBootstrapComplete();
					if (series.Buffer.BarsLoaded == 0)
						series.Buffer.MarkMissing("historical callback returned no completed bars");
				}
				catch (Exception ex)
				{
					series.Buffer.MarkError("historical bar copy failed: " + ex.Message);
					LogOnce(series.Key, "copy", "ProcessingError", ex.Message);
				}
			}
			QueueContextUpdate();
		}

		private void OnBarsUpdate(object sender, BarsUpdateEventArgs e)
		{
			if (!_started || sender == null || e == null)
				return;

			SeriesRequest series = null;
			lock (_gate)
			{
				for (int i = 0; i < _requests.Count; i++)
				{
					if (object.ReferenceEquals(_requests[i].Request, sender))
					{
						series = _requests[i];
						break;
					}
				}
				if (series == null)
					return;
				try
				{
					series.Buffer.NoteRealtimeUpdate(DateTime.UtcNow);
					CopyCompletedBars(series, false);
				}
				catch (Exception ex)
				{
					series.Buffer.MarkError("BarsRequest update failed: " + ex.Message);
					LogOnce(series.Key, "update", "ProcessingError", ex.Message);
				}
			}
			QueueContextUpdate();
		}

		private void CopyCompletedBars(SeriesRequest series, bool fromHistorical)
		{
			if (series == null || series.Request == null || series.Request.Bars == null || series.Buffer == null)
				return;

			DateTime effectiveMarket = ResolveEffectiveMarketTime();
			int count = series.Request.Bars.Count;
			if (count <= 0)
			{
				series.Buffer.TryFinalizeForming(effectiveMarket);
				return;
			}

			if (fromHistorical)
			{
				series.Buffer.Clear();
				series.Buffer.MarkLoading();
				series.NextIndex = 0;
			}

			// Re-process from NextIndex through the last bar. Always include the last bar so
			// forming OHLC updates and time-based completion are applied (Count-1 alone is unsafe).
			int from = series.NextIndex;
			if (from > count)
				from = 0;
			if (from == count && count > 0)
				from = count - 1;

			for (int i = from; i < count; i++)
			{
				EgOhlcvBar bar = new EgOhlcvBar();
				DateTime sourceTime = series.Request.Bars.GetTime(i);
				// CloseTime convention: GetTime is bar END (chart label).
				EgBarIntervalSemantics.IntervalFromCloseTime(sourceTime, series.Minutes, out bar.StartUtc, out bar.EndUtc);
				bar.Open = series.Request.Bars.GetOpen(i);
				bar.High = series.Request.Bars.GetHigh(i);
				bar.Low = series.Request.Bars.GetLow(i);
				bar.Close = series.Request.Bars.GetClose(i);
				bar.Volume = (long)series.Request.Bars.GetVolume(i);
				series.Buffer.Ingest(bar, effectiveMarket);
			}

			series.Buffer.TryFinalizeForming(effectiveMarket);
			// Leave the last index eligible for re-sync on the next update (forming OHLC).
			series.NextIndex = Math.Max(0, count - 1);
			series.Buffer.NoteRealtimeUpdate(effectiveMarket);
		}

		private DateTime ResolveEffectiveMarketTime()
		{
			if (_marketDataTimeUtc.HasValue)
				return _marketDataTimeUtc.Value;
			return DateTime.UtcNow;
		}

		private void QueueContextUpdate()
		{
			if (Interlocked.Exchange(ref _contextUpdateQueued, 1) != 0)
				return;
			ThreadPool.QueueUserWorkItem(delegate
			{
				try
				{
					EventHandler handler = ContextUpdated;
					if (_started && handler != null)
						handler(this, EventArgs.Empty);
				}
				finally
				{
					Interlocked.Exchange(ref _contextUpdateQueued, 0);
				}
			});
		}

		public EgMultiTimeframeSnapshot GetSnapshotContext()
		{
			lock (_gate)
			{
				SeriesRequest m1 = GetSeries("primary1m");
				SeriesRequest m5 = GetSeries("primary5m");
				SeriesRequest m15 = GetSeries("primary15m");
				SeriesRequest confM1 = GetSeries("confirmation1m");
				SeriesRequest confM5 = GetSeries("confirmation5m");

				EgMultiTimeframeSnapshot result = new EgMultiTimeframeSnapshot();
				result.EffectiveMarketTimeUtc = ResolveEffectiveMarketTime();
				result.AnalyticsCalculatedAtUtc = DateTime.UtcNow;
				result.BarsTimestampConvention = EgAnalyticsVersions.BarsTimestampConvention;
				result.AnalyticsVersion = EgAnalyticsVersions.AnalyticsVersion;
				result.M1Health = HealthOf(m1);
				result.M5Health = HealthOf(m5);
				result.M15Health = HealthOf(m15);
				result.ConfirmationM1Health = confM1 == null ? EgSeriesHealth.NotConfigured : HealthOf(confM1);
				result.ConfirmationM5Health = confM5 == null ? EgSeriesHealth.NotConfigured : HealthOf(confM5);
				result.ConfirmationInstrument = _confirmation == null ? null : _confirmation.FullName;

				result.Series.Add(BuildDiagnostics(m1));
				result.Series.Add(BuildDiagnostics(m5));
				result.Series.Add(BuildDiagnostics(m15));
				if (confM1 != null) result.Series.Add(BuildDiagnostics(confM1));
				else result.Series.Add(BuildNotConfigured("confirmation1m"));
				if (confM5 != null) result.Series.Add(BuildDiagnostics(confM5));
				else result.Series.Add(BuildNotConfigured("confirmation5m"));

				CollectErrors(result);

				bool m1Ok = result.M1Health == EgSeriesHealth.Healthy;
				bool m5Ok = result.M5Health == EgSeriesHealth.Healthy;
				bool m15Ok = result.M15Health == EgSeriesHealth.Healthy;

				if (m1Ok)
				{
					IList<EgOhlcvBar> session = MBEdgeGuardAnalytics.SessionBars(m1.Buffer.Bars, null);
					result.Vwap = MBEdgeGuardAnalytics.BarBasedVwap(session);
					if (!result.Vwap.HasValue)
						result.VwapUnavailableReason = "insufficient session volume or bars for bar-based VWAP";
					result.Atr1 = MBEdgeGuardAnalytics.WilderAtr(m1.Buffer.Bars, 14);
					if (!result.Atr1.HasValue)
						result.Atr1UnavailableReason = "need at least 14 completed 1m bars";
					result.Direction = MBEdgeGuardAnalytics.ObserveDirection(m1.Buffer.Bars, result.Vwap);
					result.VwapCrossings = MBEdgeGuardAnalytics.CountVwapCrossings(m1.Buffer.Bars, result.Vwap, 60);
					if (!result.VwapCrossings.HasValue)
						result.VwapCrossingsUnavailableReason = "need VWAP and enough completed bars";
					double? rel = MBEdgeGuardAnalytics.RelativeVolume(m1.Buffer.Bars, 20);
					result.RelativeVolume = rel;
					if (!rel.HasValue)
						result.RelativeVolumeUnavailableReason = "insufficient prior same-bucket history for relative volume";
					result.Activity = MBEdgeGuardAnalytics.ObserveActivity(m1.Buffer.Bars, 20);
					result.Speed = MBEdgeGuardAnalytics.ObserveSpeed(m1.Buffer.Bars, 5);
				}
				else
				{
					result.Direction = "unavailable";
					result.Activity = "unavailable";
					result.Speed = "unavailable";
					result.VwapUnavailableReason = "primary 1m series not healthy (" + result.M1Health + ")";
					result.Atr1UnavailableReason = result.VwapUnavailableReason;
					result.RelativeVolumeUnavailableReason = result.VwapUnavailableReason;
					result.VwapCrossingsUnavailableReason = result.VwapUnavailableReason;
				}

				if (m5Ok)
				{
					result.Atr5 = MBEdgeGuardAnalytics.WilderAtr(m5.Buffer.Bars, 14);
					if (!result.Atr5.HasValue)
						result.Atr5UnavailableReason = "need at least 14 completed 5m bars";
				}
				else
					result.Atr5UnavailableReason = "primary 5m series not healthy (" + result.M5Health + ")";

				if (m15Ok)
				{
					result.Atr15 = MBEdgeGuardAnalytics.WilderAtr(m15.Buffer.Bars, 14);
					if (!result.Atr15.HasValue)
						result.Atr15UnavailableReason = "need at least 14 completed 15m bars";
					result.TrendEfficiency = MBEdgeGuardAnalytics.TrendEfficiency(m15.Buffer.Bars, 20);
					if (!result.TrendEfficiency.HasValue)
						result.TrendEfficiencyUnavailableReason = "need at least 20 completed 15m bars";
				}
				else
				{
					result.Atr15UnavailableReason = "primary 15m series not healthy (" + result.M15Health + ")";
					result.TrendEfficiencyUnavailableReason = result.Atr15UnavailableReason;
				}

				result.Condition = MBEdgeGuardAnalytics.ObserveCondition(result.TrendEfficiency, result.Atr5, result.Atr15);

				// Confirmation: agree/disagree only when confirmation series healthy.
				if (confM1 == null)
				{
					result.ConfirmationAgreement = "unavailable";
					result.ConfirmationUnavailableReason = "confirmation instrument not configured";
				}
				else if (result.ConfirmationM1Health != EgSeriesHealth.Healthy)
				{
					result.ConfirmationAgreement = "unavailable";
					result.ConfirmationUnavailableReason = "confirmation 1m series is " + result.ConfirmationM1Health
						+ (confM1.Buffer != null && !string.IsNullOrEmpty(confM1.Buffer.LastError)
							? (" — " + confM1.Buffer.LastError)
							: string.Empty);
				}
				else if (!m1Ok)
				{
					result.ConfirmationAgreement = "unavailable";
					result.ConfirmationUnavailableReason = "primary analytics not healthy; cannot compare confirmation";
				}
				else
				{
					string confDir = MBEdgeGuardAnalytics.ObserveDirection(confM1.Buffer.Bars, null);
					result.ConfirmationAgreement = MBEdgeGuardAnalytics.ConfirmationAgreement(result.Direction, confDir);
					if (result.ConfirmationAgreement == "unavailable")
						result.ConfirmationUnavailableReason = "confirmation direction unclear";
				}

				bool atrOk = result.Atr1.HasValue && result.Atr5.HasValue && result.Atr15.HasValue;
				bool directionOk = result.Direction == "up" || result.Direction == "down" || result.Direction == "unclear" || result.Direction == "flat";
				bool conditionOk = result.Condition != "unavailable";
				result.ContextReady = m1Ok && m5Ok && m15Ok && atrOk && directionOk && conditionOk
					&& result.Direction != "unavailable";
				if (result.ContextReady)
					result.ContextReadyReason = "primary 1m/5m/15m healthy with ATR and direction/condition";
				else
					result.ContextReadyReason = BuildNotReadyReason(result);

				return result;
			}
		}

		private static string BuildNotReadyReason(EgMultiTimeframeSnapshot result)
		{
			StringBuilder sb = new StringBuilder();
			sb.Append("m1=").Append(result.M1Health);
			sb.Append("; m5=").Append(result.M5Health);
			sb.Append("; m15=").Append(result.M15Health);
			if (!result.Atr1.HasValue) sb.Append("; atr1 unavailable");
			if (!result.Atr5.HasValue) sb.Append("; atr5 unavailable");
			if (!result.Atr15.HasValue) sb.Append("; atr15 unavailable");
			if (result.Direction == "unavailable") sb.Append("; direction unavailable");
			return sb.ToString();
		}

		private void CollectErrors(EgMultiTimeframeSnapshot result)
		{
			for (int i = 0; i < _requests.Count; i++)
			{
				SeriesRequest s = _requests[i];
				if (s.Buffer == null)
					continue;
				if (s.Buffer.Health == EgSeriesHealth.Error || s.Buffer.Health == EgSeriesHealth.Missing)
				{
					string line = s.Key + " [" + (s.Instrument != null ? s.Instrument.FullName : "?")
						+ " " + s.Minutes + "m]: " + (s.Buffer.LastError ?? s.Buffer.Health.ToString());
					result.DiagnosticsErrors.Add(line);
				}
			}
		}

		private EgSeriesDiagnostics BuildDiagnostics(SeriesRequest series)
		{
			EgSeriesDiagnostics d = new EgSeriesDiagnostics();
			if (series == null)
				return BuildNotConfigured("unknown");
			d.SeriesKey = series.Key;
			d.InstrumentFullName = series.Instrument != null ? series.Instrument.FullName : string.Empty;
			d.IntervalValue = series.Minutes;
			d.Health = HealthWire(series.Buffer != null ? series.Buffer.Health : EgSeriesHealth.Missing);
			d.RequestStartUtc = series.RequestStartUtc;
			d.RequestCompletedUtc = series.RequestCompletedUtc;
			d.BarsLoaded = series.Buffer != null ? series.Buffer.BarsLoaded : 0;
			d.MinimumBarsRequired = series.Buffer != null ? series.Buffer.MinimumBarsRequired : 20;
			d.FirstBarUtc = series.Buffer != null ? series.Buffer.FirstBarUtc : null;
			d.LatestCompletedBarUtc = series.Buffer != null ? series.Buffer.LatestCompletedBarUtc : null;
			d.CurrentFormingStartUtc = series.Buffer != null ? series.Buffer.CurrentFormingStartUtc : null;
			d.CurrentFormingEndUtc = series.Buffer != null ? series.Buffer.CurrentFormingEndUtc : null;
			d.LatestBarUtc = d.LatestCompletedBarUtc;
			d.LatestRealtimeUpdateUtc = series.Buffer != null ? series.Buffer.LatestRealtimeUpdateUtc : null;
			d.EffectiveMarketTimeUtc = series.Buffer != null ? series.Buffer.EffectiveMarketTimeUtc : null;
			d.BarsTimestampConvention = EgAnalyticsVersions.BarsTimestampConvention;
			d.CallbackErrorCode = series.LastCallbackErrorCode;
			d.CallbackErrorMessage = series.LastCallbackErrorMessage;
			d.ProcessingError = series.Buffer != null ? series.Buffer.LastError : null;
			d.GapWarning = series.Buffer != null ? series.Buffer.LastGapWarning : null;
			d.StaleReason = series.Buffer != null && series.Buffer.Health == EgSeriesHealth.Stale
				? series.Buffer.LastError : null;
			d.AnalyticsReady = series.Buffer != null && series.Buffer.Health == EgSeriesHealth.Healthy;
			if (!string.IsNullOrEmpty(series.TradingHoursWarning) && string.IsNullOrEmpty(d.ProcessingError))
				d.ProcessingError = series.TradingHoursWarning;
			return d;
		}

		private static EgSeriesDiagnostics BuildNotConfigured(string key)
		{
			EgSeriesDiagnostics d = new EgSeriesDiagnostics();
			d.SeriesKey = key;
			d.Health = "notConfigured";
			d.ProcessingError = "confirmation instrument not configured";
			return d;
		}

		private SeriesRequest GetSeries(string key)
		{
			for (int i = 0; i < _requests.Count; i++)
				if (string.Equals(_requests[i].Key, key, StringComparison.Ordinal))
					return _requests[i];
			return null;
		}

		private static EgSeriesHealth HealthOf(SeriesRequest series)
		{
			if (series == null || series.Buffer == null)
				return EgSeriesHealth.Missing;
			return series.Buffer.Health;
		}

		private static string HealthWire(EgSeriesHealth health)
		{
			switch (health)
			{
				case EgSeriesHealth.NotConfigured: return "notConfigured";
				case EgSeriesHealth.Loading: return "loading";
				case EgSeriesHealth.Healthy: return "healthy";
				case EgSeriesHealth.Stale: return "stale";
				case EgSeriesHealth.Missing: return "missing";
				case EgSeriesHealth.Error: return "error";
				case EgSeriesHealth.Stopped: return "stopped";
				default: return "missing";
			}
		}

		private void LogOnce(string seriesKey, string stage, string diagnosticCode, string message)
		{
			string key = seriesKey + "|" + stage + "|" + diagnosticCode + "|" + message;
			DateTime now = DateTime.UtcNow;
			if (string.Equals(key, _lastLoggedErrorKey, StringComparison.Ordinal) && (now - _lastLoggedErrorUtc).TotalSeconds < 30)
				return;
			_lastLoggedErrorKey = key;
			_lastLoggedErrorUtc = now;
			try
			{
				NinjaTrader.Code.Output.Process(
					string.Format(CultureInfo.InvariantCulture,
						"[MBEdgeGuard] BarsRequest {0} stage={1} code={2} msg={3}",
						seriesKey, stage, diagnosticCode, message),
					PrintTo.OutputTab1);
			}
			catch
			{
			}
		}

		/// <summary>Long-lived request slot — must remain referenced for Update callbacks.</summary>
		private sealed class SeriesRequest
		{
			public string Key;
			public int Minutes;
			public int NextIndex;
			public Instrument Instrument;
			public BarsRequest Request;
			public EgBarSeriesBuffer Buffer;
			public bool UpdateHandlerAttached;
			public DateTime? RequestStartUtc;
			public DateTime? RequestCompletedUtc;
			public string LastCallbackErrorCode;
			public string LastCallbackErrorMessage;
			public string TradingHoursWarning;
		}
	}
}
