// MB EdgeGuard multi-timeframe BarsRequest infrastructure (.NET Framework 4.8).
// Observational only: this class requests bars and computes context; it never sends orders.

#region Using declarations
using System;
using System.Collections.Generic;
using System.Threading;
using NinjaTrader.Cbi;
using NinjaTrader.Data;
#endregion

namespace NinjaTrader.NinjaScript.AddOns.MBEdgeGuard
{
	public sealed class EgMultiTimeframeSnapshot
	{
		public EgSeriesHealth M1Health;
		public EgSeriesHealth M5Health;
		public EgSeriesHealth M15Health;
		public EgSeriesHealth ConfirmationM1Health;
		public EgSeriesHealth ConfirmationM5Health;
		public double? Vwap;
		public double? Atr1;
		public double? Atr5;
		public double? Atr15;
		public double? TrendEfficiency;
		public string Direction = "unclear";
		public string Activity = "normal";
		public string Speed = "normal";
		public string Condition = "unclear";
		public string ConfirmationInstrument;
		public string ConfirmationAgreement = "unavailable";
	}

	/// <summary>
	/// Owns independent AddOn BarsRequest subscriptions.  NinjaTrader 8 exposes
	/// BarsRequest.Update and Request(Dispatcher, callback); request creation is
	/// isolated here so an API/provider failure remains observational and visible.
	/// </summary>
	public sealed class MultiTimeframeController : IDisposable
	{
		private readonly object _gate = new object();
		private readonly List<SeriesRequest> _requests = new List<SeriesRequest>();
		private Instrument _primary;
		private Instrument _confirmation;
		private bool _started;
		private int _contextUpdateQueued;
		private int _lookbackDays = 30;

		public event EventHandler ContextUpdated;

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
				return;

			List<SeriesRequest> requestsToStart;
			lock (_gate)
			{
				_primary = primary;
				_confirmation = confirmation;
				_started = true;
				AddSeries(primary, 1, 20000, "m1");
				AddSeries(primary, 5, 5000, "m5");
				AddSeries(primary, 15, 2000, "m15");
				if (confirmation != null)
				{
					AddSeries(confirmation, 1, 20000, "confM1");
					AddSeries(confirmation, 5, 5000, "confM5");
				}
				requestsToStart = new List<SeriesRequest>(_requests);
			}
			for (int i = 0; i < requestsToStart.Count; i++)
				RequestHistorical(requestsToStart[i]);
		}

		public void Stop()
		{
			lock (_gate)
			{
				_started = false;
				for (int i = 0; i < _requests.Count; i++)
				{
					SeriesRequest series = _requests[i];
					try { series.Request.Update -= OnBarsUpdate; } catch { }
					try { series.Request.Dispose(); } catch { }
				}
				_requests.Clear();
				_primary = null;
				_confirmation = null;
			}
		}

		public void Dispose()
		{
			Stop();
		}

		private void AddSeries(Instrument instrument, int minutes, int capacity, string key)
		{
			SeriesRequest series = new SeriesRequest();
			series.Key = key;
			series.Buffer = new EgBarSeriesBuffer(capacity);
			series.Minutes = minutes;
			series.Instrument = instrument;
			try
			{
				BarsPeriod period = new BarsPeriod { BarsPeriodType = BarsPeriodType.Minute, Value = minutes };
				series.Request = new BarsRequest(
					instrument,
					DateTime.Now.AddDays(-LookbackDays),
					DateTime.Now);
				series.Request.BarsPeriod = period;
				series.Request.Update += OnBarsUpdate;
			}
			catch (Exception ex)
			{
				series.Buffer.Health = EgSeriesHealth.Error;
				series.Buffer.LastError = "BarsRequest creation failed: " + ex.Message;
			}
			_requests.Add(series);
		}

		private void RequestHistorical(SeriesRequest series)
		{
			if (series.Request == null || series.Instrument == null)
				return;
			try
			{
				// NT8 documented AddOn API: BarsRequest.Request(Action<BarsRequest, ErrorCode, string>).
				series.Request.Request(new Action<BarsRequest, ErrorCode, string>((bars, errorCode, errorMessage) =>
				{
					if (errorCode != ErrorCode.NoError)
					{
						series.Buffer.Health = EgSeriesHealth.Error;
						series.Buffer.LastError = string.IsNullOrEmpty(errorMessage)
							? "BarsRequest failed: " + errorCode.ToString()
							: errorMessage;
					}
					else
					{
						CopyCompletedBars(series);
					}
				}));
			}
			catch (Exception ex)
			{
				series.Buffer.Health = EgSeriesHealth.Error;
				series.Buffer.LastError = "BarsRequest request failed: " + ex.Message;
			}
		}

		private void OnBarsUpdate(object sender, BarsUpdateEventArgs e)
		{
			// Keep the AddOn callback lightweight: copy completed bars into bounded buffers.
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
			}
			if (series == null)
				return;

			CopyCompletedBars(series);
		}

		private void CopyCompletedBars(SeriesRequest series)
		{
			if (series == null || series.Request == null || series.Request.Bars == null)
				return;
			lock (_gate)
			{
				try
				{
					int completedCount = Math.Max(0, series.Request.Bars.Count - 1);
					for (int i = series.NextIndex; i < completedCount; i++)
					{
						EgOhlcvBar bar = new EgOhlcvBar();
						bar.StartUtc = series.Request.Bars.GetTime(i).ToUniversalTime();
						bar.EndUtc = bar.StartUtc.AddMinutes(series.Minutes);
						bar.Open = series.Request.Bars.GetOpen(i);
						bar.High = series.Request.Bars.GetHigh(i);
						bar.Low = series.Request.Bars.GetLow(i);
						bar.Close = series.Request.Bars.GetClose(i);
						bar.Volume = (long)series.Request.Bars.GetVolume(i);
						bar.IsComplete = true;
						series.Buffer.TryAddCompleted(bar);
					}
					series.NextIndex = completedCount;
					QueueContextUpdate();
				}
				catch (Exception ex)
				{
					series.Buffer.Health = EgSeriesHealth.Error;
					series.Buffer.LastError = "BarsRequest update failed: " + ex.Message;
				}
			}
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
				EgBarSeriesBuffer m1 = GetBuffer("m1");
				EgBarSeriesBuffer m5 = GetBuffer("m5");
				EgBarSeriesBuffer m15 = GetBuffer("m15");
				EgBarSeriesBuffer confM1 = GetBuffer("confM1");
				EgBarSeriesBuffer confM5 = GetBuffer("confM5");
				EgMultiTimeframeSnapshot result = new EgMultiTimeframeSnapshot();
				result.M1Health = HealthOf(m1);
				result.M5Health = HealthOf(m5);
				result.M15Health = HealthOf(m15);
				result.ConfirmationM1Health = HealthOf(confM1);
				result.ConfirmationM5Health = HealthOf(confM5);
				result.ConfirmationInstrument = _confirmation == null ? null : _confirmation.FullName;

				if (m1 != null && m1.Health == EgSeriesHealth.Healthy)
				{
					result.Vwap = MBEdgeGuardAnalytics.BarBasedVwap(MBEdgeGuardAnalytics.SessionBars(m1.Bars, null));
					result.Atr1 = MBEdgeGuardAnalytics.WilderAtr(m1.Bars, 14);
					result.Direction = MBEdgeGuardAnalytics.ObserveDirection(m1.Bars, result.Vwap);
					result.Activity = MBEdgeGuardAnalytics.ObserveActivity(m1.Bars, 20);
					result.Speed = MBEdgeGuardAnalytics.ObserveSpeed(m1.Bars, 5);
				}
				if (m5 != null && m5.Health == EgSeriesHealth.Healthy)
					result.Atr5 = MBEdgeGuardAnalytics.WilderAtr(m5.Bars, 14);
				if (m15 != null && m15.Health == EgSeriesHealth.Healthy)
				{
					result.Atr15 = MBEdgeGuardAnalytics.WilderAtr(m15.Bars, 14);
					result.TrendEfficiency = MBEdgeGuardAnalytics.TrendEfficiency(m15.Bars, 20);
				}
				result.Condition = MBEdgeGuardAnalytics.ObserveCondition(result.TrendEfficiency, result.Atr5, result.Atr15);
				result.ConfirmationAgreement = MBEdgeGuardAnalytics.ConfirmationAgreement(
					result.Direction,
					confM1 == null ? "unavailable" : MBEdgeGuardAnalytics.ObserveDirection(confM1.Bars, null));
				return result;
			}
		}

		private EgBarSeriesBuffer GetBuffer(string key)
		{
			for (int i = 0; i < _requests.Count; i++)
				if (string.Equals(_requests[i].Key, key, StringComparison.Ordinal))
					return _requests[i].Buffer;
			return null;
		}

		private static EgSeriesHealth HealthOf(EgBarSeriesBuffer buffer)
		{
			return buffer == null ? EgSeriesHealth.Missing : buffer.Health;
		}

		private sealed class SeriesRequest
		{
			public string Key;
			public int Minutes;
			public int NextIndex;
			public Instrument Instrument;
			public BarsRequest Request;
			public EgBarSeriesBuffer Buffer;
		}
	}
}
