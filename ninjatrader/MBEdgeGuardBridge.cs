// MB EdgeGuard Bridge — NinjaTrader 8 AddOn
// Market observation plus Simulator-provider + allowlist-guarded SIM order routing only.
// Live/Playback/broker demo accounts are rejected before any order API call.
// Compatible with NinjaTrader's .NET Framework 4.8 NinjaScript environment.
// Manual compile inside NinjaTrader is required; this file is not compiled by the EdgeGuard solution.

#region Using declarations
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NinjaTrader.Cbi;
using NinjaTrader.Data;
using NinjaTrader.Gui;
using NinjaTrader.Gui.Tools;
using NinjaTrader.NinjaScript;
using NinjaTrader.NinjaScript.AddOns.MBEdgeGuard;
#endregion

namespace NinjaTrader.NinjaScript.AddOns
{
	public class MBEdgeGuardBridge : AddOnBase
	{
		private NTMenuItem _menuItem;
		private NTMenuItem _newMenu;
		private BridgeConfigWindow _configWindow;

		protected override void OnStateChange()
		{
			if (State == State.SetDefaults)
			{
				Description = @"MB EdgeGuard named-pipe bridge for market observation and Simulator-allowlist SIM execution.";
				Name = "MBEdgeGuardBridge";
			}
			else if (State == State.Active)
			{
				BridgeRuntime.Instance.EnsureStarted();
			}
			else if (State == State.Terminated)
			{
				try
				{
					if (_configWindow != null)
					{
						_configWindow.CleanupSafely();
						_configWindow.Close();
						_configWindow = null;
					}
				}
				catch
				{
				}

				BridgeRuntime.Instance.Shutdown();
			}
		}

		protected override void OnWindowCreated(Window window)
		{
			ControlCenter cc = window as ControlCenter;
			if (cc == null)
				return;

			_newMenu = cc.FindFirst("ControlCenterMenuItemNew") as NTMenuItem;
			if (_newMenu == null)
				return;

			_menuItem = new NTMenuItem
			{
				Header = "MB EdgeGuard Bridge",
				Style = Application.Current.TryFindResource("MainMenuItem") as Style
			};
			_menuItem.Click += OnMenuItemClick;
			_newMenu.Items.Add(_menuItem);
		}

		protected override void OnWindowDestroyed(Window window)
		{
			if (_menuItem != null && _newMenu != null && window is ControlCenter)
			{
				_menuItem.Click -= OnMenuItemClick;
				_newMenu.Items.Remove(_menuItem);
				_menuItem = null;
				_newMenu = null;
			}
		}

		private void OnMenuItemClick(object sender, RoutedEventArgs e)
		{
			if (_configWindow == null)
			{
				_configWindow = new BridgeConfigWindow();
				_configWindow.Closed += OnConfigWindowClosed;
				_configWindow.Show();
			}
			else
			{
				_configWindow.Activate();
			}
		}

		private void OnConfigWindowClosed(object sender, EventArgs e)
		{
			BridgeConfigWindow window = sender as BridgeConfigWindow;
			if (window != null)
			{
				window.Closed -= OnConfigWindowClosed;
				window.CleanupSafely();
			}
			_configWindow = null;
		}
	}

	/// <summary>
	/// Process-wide singleton so NinjaScript recompilation cannot leave duplicate pipe servers
	/// or duplicate account/instrument subscriptions.
	/// </summary>
	internal sealed class BridgeRuntime
	{
		private static readonly object Sync = new object();
		private static BridgeRuntime _instance;
		private static int _ownerToken;

		private readonly object _stateGate = new object();
		private CancellationTokenSource _cts;
		private Task _pipeTask;
		private NamedPipeServerStream _server;
		private Instrument _instrument;
		private Account _account;
		private bool _marketSubscribed;
		private bool _depthSubscribed;
		private string _depthCapability = "NOT_OBSERVED";
		private string _depthError = null;
		private bool _accountSubscribed;
		private bool _connectionSubscribed;
		private bool _running;
		private bool _dashboardConnected;
		private long _sequence;
		private string _lastError = string.Empty;
		private BridgeSettings _settings = BridgeSettings.LoadOrDefault();
		private SnapshotState _latest = SnapshotState.CreateUnconfigured();
		private DateTime _lastPublishUtc = DateTime.MinValue;
		private int _workingOrderCount;
		private string _latestExecution = null;
		private string _connectionProvider = "NinjaTrader";
		private bool _ntConnected = true;
		private MultiTimeframeController _mtf;
		private EgOutboundPump _outbound;
		private EgExecutionEngine _execution;
		private int _subscriptionGeneration;
		private int _activeSubscriptionCount;
		private bool _duplicateSubscriptionWarning;
		private DateTime _lastContextRefreshUtc = DateTime.MinValue;
		private DateTime _lastHealthPublishUtc = DateTime.MinValue;
		private int _contextRefreshQueued;

		public static BridgeRuntime Instance
		{
			get
			{
				lock (Sync)
				{
					if (_instance == null)
						_instance = new BridgeRuntime();
					return _instance;
				}
			}
		}

		public BridgeSettings Settings
		{
			get { lock (_stateGate) return _settings.Clone(); }
		}

		public SnapshotState LatestSnapshot
		{
			get { lock (_stateGate) return _latest.Clone(); }
		}

		public void EnsureStarted()
		{
			lock (Sync)
			{
				if (_ownerToken == 0)
					_ownerToken = 1;

				if (_cts != null)
					return;

				_cts = new CancellationTokenSource();
				_outbound = new EgOutboundPump();
				_outbound.Start();
				_execution = new EgExecutionEngine();
				_execution.Bind(null, null, _outbound, NextSequence);
				_pipeTask = Task.Factory.StartNew(() => RunPipeLoop(_cts.Token), _cts.Token, TaskCreationOptions.LongRunning, TaskScheduler.Default);

				if (!_connectionSubscribed)
				{
					Connection.ConnectionStatusUpdate += OnConnectionStatusUpdate;
					_connectionSubscribed = true;
				}

				if (_settings.IsConfigured)
					TryStartSubscriptions(_settings);
			}
		}

		public void Shutdown()
		{
			lock (Sync)
			{
				StopSubscriptionsInternal();

				if (_outbound != null)
				{
					try { _outbound.Dispose(); } catch { }
					_outbound = null;
				}
				_execution = null;

				if (_connectionSubscribed)
				{
					Connection.ConnectionStatusUpdate -= OnConnectionStatusUpdate;
					_connectionSubscribed = false;
				}

				if (_cts != null)
				{
					try { _cts.Cancel(); } catch { }
				}

				try
				{
					if (_server != null)
					{
						_server.Dispose();
						_server = null;
					}
				}
				catch
				{
				}

				if (_pipeTask != null)
				{
					try { _pipeTask.Wait(2000); } catch { }
					_pipeTask = null;
				}

				if (_cts != null)
				{
					_cts.Dispose();
					_cts = null;
				}

				_running = false;
				_dashboardConnected = false;
				_instance = null;
				_ownerToken = 0;
			}
		}

		public string ApplyAndStart(string instrumentFullName, string accountName, int snapshotsPerSecond, string confirmationInstrumentFullName)
		{
			lock (_stateGate)
			{
				Instrument instrument = Instrument.GetInstrument(instrumentFullName);
				if (instrument == null)
				{
					_lastError = "Instrument not found: " + instrumentFullName;
					_latest = SnapshotState.CreateSetupRequired(_lastError);
					return _lastError;
				}

				Account account = FindAccount(accountName);
				if (account == null)
				{
					_lastError = "Account not found: " + accountName;
					_latest = SnapshotState.CreateSetupRequired(_lastError);
					return _lastError;
				}

				if (!string.IsNullOrWhiteSpace(confirmationInstrumentFullName))
				{
					Instrument confirmation = Instrument.GetInstrument(confirmationInstrumentFullName);
					if (confirmation == null)
					{
						_lastError = "Confirmation instrument not found: " + confirmationInstrumentFullName;
						_latest = SnapshotState.CreateSetupRequired(_lastError);
						return _lastError;
					}
					_settings.ConfirmationInstrumentFullName = confirmation.FullName;
				}
				else
				{
					_settings.ConfirmationInstrumentFullName = string.Empty;
				}

				_settings.InstrumentFullName = instrument.FullName;
				_settings.AccountName = account.Name;
				_settings.PipeName = "MBEdgeGuard.Live.v1";
				_settings.SnapshotsPerSecond = Math.Max(1, Math.Min(10, snapshotsPerSecond));
				_settings.Save();

				StopSubscriptionsInternal();
				TryStartSubscriptions(_settings);
				_lastError = string.Empty;
				return null;
			}
		}

		public void StopPublishing()
		{
			lock (_stateGate)
			{
				StopSubscriptionsInternal();
				_running = false;
				_latest = SnapshotState.CreateStopped(_settings);
				_lastError = string.Empty;
			}
		}

		internal string GetMultiTimeframeStatusSummary()
		{
			lock (_stateGate)
			{
				if (_mtf == null)
					return "MTF: (not started)";
				try
				{
					EgMultiTimeframeSnapshot ctx = _mtf.GetSnapshotContext();
					StringBuilder sb = new StringBuilder();
					sb.AppendLine("MTF ready: " + ctx.ContextReady + " (" + (ctx.ContextReadyReason ?? "") + ")");
					for (int i = 0; i < ctx.Series.Count; i++)
					{
						EgSeriesDiagnostics d = ctx.Series[i];
						sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
							"  {0}: {1} bars={2}/{3} updates={4} lastUpdate={5} ageMin={6} err={7}",
							d.SeriesKey,
							d.Health,
							d.BarsLoaded,
							d.MinimumBarsRequired,
							d.BarsUpdateEventCount,
							d.LastBarsUpdateEventUtc.HasValue ? d.LastBarsUpdateEventUtc.Value.ToUniversalTime().ToString("HH:mm:ss") : "none",
							d.SeriesAgeMinutes.HasValue ? d.SeriesAgeMinutes.Value.ToString("F1", CultureInfo.InvariantCulture) : "-",
							string.IsNullOrEmpty(d.StaleReason)
								? (string.IsNullOrEmpty(d.ProcessingError) ? (d.CallbackErrorMessage ?? "-") : d.ProcessingError)
								: d.StaleReason));
					}
					return sb.ToString().TrimEnd();
				}
				catch (Exception ex)
				{
					return "MTF: status failed — " + ex.Message;
				}
			}
		}

		private void TryStartSubscriptions(BridgeSettings settings)
		{
			Instrument instrument = Instrument.GetInstrument(settings.InstrumentFullName);
			Account account = FindAccount(settings.AccountName);

			if (instrument == null || account == null)
			{
				_running = false;
				_lastError = "Configured instrument or account is not available.";
				_latest = SnapshotState.CreateSetupRequired(_lastError);
				return;
			}

			_instrument = instrument;
			_account = account;
			_subscriptionGeneration++;
			int generation = _subscriptionGeneration;

			if (_marketSubscribed || _accountSubscribed)
				_duplicateSubscriptionWarning = true;

			instrument.Dispatcher.InvokeAsync(() =>
			{
				if (generation != _subscriptionGeneration)
					return;
				if (!_marketSubscribed)
				{
					instrument.MarketData.Update += OnMarketDataUpdate;
					_marketSubscribed = true;
					_activeSubscriptionCount++;
				}
				TrySubscribeMarketDepth(instrument);
				UpdatePumpSubscriptionMetrics();
			});

			account.AccountItemUpdate += OnAccountItemUpdate;
			account.PositionUpdate += OnPositionUpdate;
			account.OrderUpdate += OnOrderUpdate;
			account.ExecutionUpdate += OnExecutionUpdate;
			_accountSubscribed = true;
			_activeSubscriptionCount += 4;
			_running = true;
			Instrument confirmation = string.IsNullOrWhiteSpace(settings.ConfirmationInstrumentFullName)
				? null
				: Instrument.GetInstrument(settings.ConfirmationInstrumentFullName);
			_mtf = new MultiTimeframeController();
			_mtf.ContextUpdated += OnMultiTimeframeContextUpdated;
			_mtf.Start(instrument, confirmation, settings.HistoricalLookbackDays);

			if (_execution == null)
				_execution = new EgExecutionEngine();
			if (_outbound == null)
			{
				_outbound = new EgOutboundPump();
				_outbound.Start();
			}
			_execution.Bind(account, instrument, _outbound, NextSequence);
			UpdatePumpSubscriptionMetrics();

			RefreshSnapshotFromCurrentState("LIVE DATA CONNECTED",
				"Real NinjaTrader data is flowing. Multi-timeframe context is loading.");
			// Kick MTF catch-up immediately so Host does not sit on ContextJson=null / NO_MNQ_BAR
			// while waiting for the first BarsUpdate after Start.
			ScheduleContextRefresh();
			if (_execution != null)
				_execution.PublishAccountSnapshot();
		}

		private void StopSubscriptionsInternal()
		{
			_subscriptionGeneration++;
			if (_mtf != null)
			{
				try { _mtf.ContextUpdated -= OnMultiTimeframeContextUpdated; } catch { }
				try { _mtf.Stop(); } catch { }
				try { _mtf.Dispose(); } catch { }
				_mtf = null;
			}

			if (_marketSubscribed && _instrument != null)
			{
				Instrument instrument = _instrument;
				try
				{
					instrument.Dispatcher.InvokeAsync(() =>
					{
						instrument.MarketData.Update -= OnMarketDataUpdate;
						if (_depthSubscribed)
						{
							try { instrument.MarketDepth.Update -= OnMarketDepthUpdate; } catch { }
							_depthSubscribed = false;
						}
					});
				}
				catch
				{
				}
				_marketSubscribed = false;
			}

			if (_accountSubscribed && _account != null)
			{
				try
				{
					_account.AccountItemUpdate -= OnAccountItemUpdate;
					_account.PositionUpdate -= OnPositionUpdate;
					_account.OrderUpdate -= OnOrderUpdate;
					_account.ExecutionUpdate -= OnExecutionUpdate;
				}
				catch
				{
				}
				_accountSubscribed = false;
			}

			_instrument = null;
			_account = null;
			_workingOrderCount = 0;
			_activeSubscriptionCount = 0;
			_duplicateSubscriptionWarning = false;
			UpdatePumpSubscriptionMetrics();
			if (_execution != null)
				_execution.Bind(null, null, _outbound, NextSequence);
		}

		private long NextSequence()
		{
			lock (_stateGate)
			{
				_sequence++;
				return _sequence;
			}
		}

		private void UpdatePumpSubscriptionMetrics()
		{
			if (_outbound != null)
				_outbound.SetSubscriptionCounts(_activeSubscriptionCount, _duplicateSubscriptionWarning);
		}

		private void ScheduleContextRefresh()
		{
			if (Interlocked.CompareExchange(ref _contextRefreshQueued, 1, 0) != 0)
				return;
			ThreadPool.QueueUserWorkItem(_ =>
			{
				try
				{
					RefreshContextOffCallback();
				}
				finally
				{
					Interlocked.Exchange(ref _contextRefreshQueued, 0);
				}
			});
		}

		private void RefreshContextOffCallback()
		{
			lock (_stateGate)
			{
				if (!_running)
					return;
				SnapshotState next = _latest.Clone();
				ApplyMultiTimeframeContext(next);
				ApplyNeutralDecision(next);
				_latest = next;
				_lastContextRefreshUtc = DateTime.UtcNow;
			}
			// ServeClient owns the configured publish cadence. Updating context here
			// must not turn every BarsUpdate callback into an outbound snapshot.
		}

		private void PublishReplaceableSnapshot(bool fullResync)
		{
			EgOutboundPump pump = _outbound;
			if (pump == null)
				return;

			SnapshotState snap;
			lock (_stateGate)
			{
				snap = _latest.Clone();
				snap.DashboardConnected = _dashboardConnected;
				_sequence++;
				snap.Sequence = _sequence;
				snap.SentAtUtc = DateTime.UtcNow;
				_lastPublishUtc = snap.SentAtUtc;
			}

			string json = snap.ToJson();
			string key = fullResync ? "snapshot-full" : "snapshot";
			pump.EnqueueReplaceable(key, "snapshot", json);
		}

		private void OnMultiTimeframeContextUpdated(object sender, EventArgs e)
		{
			// Coalesce analytics off the BarsUpdate callback — never on L1 ticks.
			ScheduleContextRefresh();

			try
			{
				EgOutboundPump pump = _outbound;
				MultiTimeframeController mtf;
				lock (_stateGate) mtf = _mtf;
				if (pump == null || mtf == null)
					return;

				EgMultiTimeframeSnapshot ctx = mtf.GetSnapshotContext();
				if (ctx == null || !ctx.LatestCompleted1mEndUtc.HasValue)
					return;

				string json = string.Format(CultureInfo.InvariantCulture,
					"{{\"schemaVersion\":1,\"type\":\"completedBar\",\"source\":\"ninjatrader\",\"sequence\":{0},\"sentAtUtc\":\"{1}\"," +
					"\"endUtc\":\"{2}\",\"high\":{3},\"low\":{4},\"close\":{5}}}",
					NextSequence(),
					DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
					ctx.LatestCompleted1mEndUtc.Value.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture),
					(ctx.LatestCompleted1mHigh ?? 0).ToString("0.########", CultureInfo.InvariantCulture),
					(ctx.LatestCompleted1mLow ?? 0).ToString("0.########", CultureInfo.InvariantCulture),
					(ctx.LatestCompleted1mClose ?? 0).ToString("0.########", CultureInfo.InvariantCulture));
				pump.EnqueueCritical("completedBar", json);
			}
			catch
			{
			}
		}

		internal static Account FindAccount(string accountName)
		{
			if (string.IsNullOrWhiteSpace(accountName))
				return null;

			lock (Account.All)
			{
				foreach (Account account in Account.All)
				{
					if (account != null && string.Equals(account.Name, accountName, StringComparison.OrdinalIgnoreCase))
						return account;
				}
			}
			return null;
		}

		private void OnMarketDataUpdate(object sender, MarketDataEventArgs e)
		{
        // Hot path: update compact latest values only. No analytics snapshot build, no serialize, no pipe I/O.
			var sw = System.Diagnostics.Stopwatch.StartNew();
			try
			{
				if (e == null)
					return;

				double? bid = null;
				double? ask = null;
				double? last = null;
				long? lastTradeVolume = null;
				long? bidSize = null;
				long? askSize = null;
				DateTime time = e.Time;
				DateTime receivedLocal = DateTime.UtcNow;

				if (e.MarketDataType == MarketDataType.Bid)
				{
					bid = e.Price;
					if (e.Volume > 0)
						bidSize = (long)e.Volume;
				}
				else if (e.MarketDataType == MarketDataType.Ask)
				{
					ask = e.Price;
					if (e.Volume > 0)
						askSize = (long)e.Volume;
				}
				else if (e.MarketDataType == MarketDataType.Last)
				{
					last = e.Price;
					if (e.Volume > 0)
						lastTradeVolume = (long)e.Volume;
				}

				lock (_stateGate)
				{
					if (!_running || _instrument == null)
						return;

					SnapshotState next = _latest;
					next.Configured = true;
					next.Running = true;
					next.InstrumentSubscribed = _marketSubscribed;
					next.AccountSubscribed = _accountSubscribed;
					next.Instrument = _instrument.FullName;
					next.TickSize = _instrument.MasterInstrument != null ? (double?)_instrument.MasterInstrument.TickSize : null;
					next.MarketDataTimeUtc = time.ToUniversalTime();
					next.BridgeReceiveUtc = receivedLocal;
					next.LastError = null;
					next.ConnectionState = _ntConnected ? "live" : "offline";
					next.Provider = string.IsNullOrEmpty(_connectionProvider) ? "NinjaTrader" : _connectionProvider;

					if (_mtf != null)
						_mtf.NotifyMarketDataTime(next.MarketDataTimeUtc.Value);

					if (bid.HasValue) next.Bid = bid;
					if (ask.HasValue) next.Ask = ask;
					if (last.HasValue) next.Last = last;
					if (lastTradeVolume.HasValue) next.LastTradeVolume = lastTradeVolume;
					if (bidSize.HasValue) next.BidSize = bidSize;
					if (askSize.HasValue) next.AskSize = askSize;
					next.LocalSequence = unchecked(next.LocalSequence + 1);
					next.DepthCapability = _depthCapability;
					// Intentionally no ApplyMultiTimeframeContext here — that runs coalesced off completed-bar path.
				}
			}
			catch (Exception ex)
			{
				lock (_stateGate)
				{
					_lastError = ex.Message;
					_latest.LastError = ex.Message;
				}
			}
			finally
			{
				sw.Stop();
				if (_outbound != null)
					_outbound.RecordCallbackMs(sw.Elapsed.TotalMilliseconds);
			}
		}

		private void TrySubscribeMarketDepth(Instrument instrument)
		{
			// Optional Level II — never fabricate. Capability becomes AVAILABLE only when events observed.
			try
			{
				if (_depthSubscribed || instrument == null)
					return;
				instrument.MarketDepth.Update += OnMarketDepthUpdate;
				_depthSubscribed = true;
				_depthCapability = "AVAILABLE_WITH_LIMITATIONS";
			}
			catch (Exception ex)
			{
				_depthCapability = "NOT_ENTITLED_OR_UNSUPPORTED";
				_depthError = ex.Message;
			}
		}

		private void OnMarketDepthUpdate(object sender, MarketDepthEventArgs e)
		{
			// Observational only — enqueue values into snapshot last-depth fields; Host records asynchronously.
			try
			{
				if (e == null) return;
				lock (_stateGate)
				{
					if (!_running) return;
					SnapshotState next = _latest.Clone();
					next.DepthSide = e.MarketDataType == MarketDataType.Ask ? "Ask" : "Bid";
					next.DepthOperation = e.Operation.ToString();
					next.DepthLevel = e.Position;
					next.DepthPrice = e.Price;
					next.DepthSize = e.Volume;
					next.DepthReceiveUtc = DateTime.UtcNow;
					next.DepthObserved = true;
					_depthCapability = "AVAILABLE";
					_latest = next;
				}
			}
			catch
			{
			}
		}

		private void OnAccountItemUpdate(object sender, AccountItemEventArgs e)
		{
			try
			{
				if (e == null || e.Account == null)
					return;

				lock (_stateGate)
				{
					if (_account == null || e.Account != _account)
						return;

					SnapshotState next = _latest.Clone();
					next.AccountName = _account.Name;
					if (e.AccountItem == AccountItem.UnrealizedProfitLoss)
						next.UnrealizedPnl = e.Value;
					else if (e.AccountItem == AccountItem.RealizedProfitLoss)
						next.RealizedPnl = e.Value;
					ApplyNeutralDecision(next);
					_latest = next;
				}
			}
			catch
			{
			}
		}

		private void OnPositionUpdate(object sender, PositionEventArgs e)
		{
			try
			{
				if (e == null || e.Position == null || e.Position.Instrument == null)
					return;

				lock (_stateGate)
				{
					if (_account == null || e.Position.Account != _account)
						return;
					if (_instrument == null || e.Position.Instrument != _instrument)
						return;

					SnapshotState next = _latest.Clone();
					next.AccountName = _account.Name;
					double qty = e.Position.Quantity;
					if (qty > 0)
					{
						next.Position = "long";
						next.Quantity = (int)Math.Abs(qty);
					}
					else if (qty < 0)
					{
						next.Position = "short";
						next.Quantity = (int)Math.Abs(qty);
					}
					else
					{
						next.Position = "flat";
						next.Quantity = 0;
					}
					next.AveragePrice = e.Position.AveragePrice;
					ApplyNeutralDecision(next);
					_latest = next;
				}
				if (_execution != null)
					_execution.OnPositionEvent(e);
			}
			catch
			{
			}
		}

		private void OnOrderUpdate(object sender, OrderEventArgs e)
		{
			try
			{
				if (e == null || e.Order == null || e.Order.Instrument == null)
					return;

				lock (_stateGate)
				{
					if (_account == null || e.Order.Account != _account)
						return;
					if (_instrument == null || e.Order.Instrument != _instrument)
						return;

					// Count working orders for selected instrument only.
					int working = 0;
					foreach (Order order in _account.Orders)
					{
						if (order == null || order.Instrument != _instrument)
							continue;
						if (order.OrderState == OrderState.Working || order.OrderState == OrderState.Accepted || order.OrderState == OrderState.TriggerPending)
							working++;
					}
					_workingOrderCount = working;

					SnapshotState next = _latest.Clone();
					next.WorkingOrderCount = _workingOrderCount;
					ApplyNeutralDecision(next);
					_latest = next;
				}
				if (_execution != null)
					_execution.OnOrderEvent(e);
			}
			catch
			{
			}
		}

		private void OnExecutionUpdate(object sender, ExecutionEventArgs e)
		{
			try
			{
				if (e == null || e.Execution == null || e.Execution.Instrument == null)
					return;

				lock (_stateGate)
				{
					if (_account == null || e.Execution.Account != _account)
						return;
					if (_instrument == null || e.Execution.Instrument != _instrument)
						return;

					_latestExecution = string.Format(CultureInfo.InvariantCulture,
						"{0} {1} @ {2}",
						e.Execution.MarketPosition,
						e.Execution.Quantity,
						e.Execution.Price);

					SnapshotState next = _latest.Clone();
					next.LatestExecution = _latestExecution;
					ApplyNeutralDecision(next);
					_latest = next;
				}
				if (_execution != null)
					_execution.OnExecutionEvent(e);
			}
			catch
			{
			}
		}

		private void OnConnectionStatusUpdate(object sender, ConnectionStatusEventArgs e)
		{
			try
			{
				if (e == null)
					return;

				string provider = e.Connection != null ? e.Connection.Options.Name : "NinjaTrader";
				bool connected = e.Status == ConnectionStatus.Connected;

				lock (_stateGate)
				{
					_connectionProvider = provider;
					_ntConnected = connected;
					SnapshotState next = _latest.Clone();
					next.Provider = provider;
					next.ConnectionState = connected ? "live" : "offline";
					if (!connected)
					{
						next.DecisionState = "offline";
						next.Headline = "BRIDGE OFFLINE";
						next.Explanation = "NinjaTrader connection is not connected.";
						next.WhatToWaitFor = new List<string>();
						next.Blockers = new List<string>();
					}
					else if (_running)
					{
						ApplyNeutralDecision(next);
					}
					_latest = next;
				}
			}
			catch
			{
			}
		}

		private void RefreshSnapshotFromCurrentState(string headline, string explanation)
		{
			SnapshotState next = _latest.Clone();
			next.Configured = true;
			next.Running = _running;
			next.InstrumentSubscribed = _marketSubscribed;
			next.AccountSubscribed = _accountSubscribed;
			next.DashboardConnected = _dashboardConnected;
			next.Instrument = _settings.InstrumentFullName;
			next.AccountName = _settings.AccountName;
			next.Provider = string.IsNullOrEmpty(_connectionProvider) ? "NinjaTrader" : _connectionProvider;
			next.ConnectionState = _ntConnected ? "live" : "offline";
			next.Direction = "unclear";
			next.Activity = "normal";
			next.Speed = "normal";
			next.Condition = "unclear";
			ApplyMultiTimeframeContext(next);
			next.Headline = headline;
			next.Explanation = explanation;
			next.DecisionState = _ntConnected ? "wait" : "offline";
			next.WhatToWaitFor = new List<string> { "Market-analysis engine will be added and tested in a later checkpoint." };
			next.Blockers = new List<string>();
			next.SuggestedContracts = null;
			next.BufferRemaining = null;
			next.MaximumPlannedRisk = null;
			if (_instrument != null && _instrument.MasterInstrument != null)
				next.TickSize = _instrument.MasterInstrument.TickSize;
			_latest = next;
		}

		private void ApplyMultiTimeframeContext(SnapshotState next)
		{
			if (_mtf == null)
			{
				next.ContextStatus = "loading";
				next.ContextJson = null;
				next.Direction = "unclear";
				next.Activity = "normal";
				next.Speed = "normal";
				next.Condition = "unclear";
				return;
			}

			EgMultiTimeframeSnapshot context = _mtf.GetSnapshotContext();
			next.ContextJson = SnapshotState.ContextToJson(context);

			bool anyLoading = context.M1Health == EgSeriesHealth.Loading
				|| context.M5Health == EgSeriesHealth.Loading
				|| context.M15Health == EgSeriesHealth.Loading;
			bool anyFailed = context.M1Health == EgSeriesHealth.Error || context.M1Health == EgSeriesHealth.Missing
				|| context.M5Health == EgSeriesHealth.Error || context.M5Health == EgSeriesHealth.Missing
				|| context.M15Health == EgSeriesHealth.Error || context.M15Health == EgSeriesHealth.Missing;
			bool anyStale = context.M1Health == EgSeriesHealth.Stale
				|| context.M5Health == EgSeriesHealth.Stale
				|| context.M15Health == EgSeriesHealth.Stale;

			if (context.ContextReady)
			{
				next.ContextStatus = "active";
				next.Direction = MapWireDirection(context.Direction);
				next.Activity = MapWireActivity(context.Activity);
				next.Speed = MapWireSpeed(context.Speed);
				next.Condition = MapWireCondition(context.Condition);
			}
			else if (anyStale)
			{
				next.ContextStatus = "stale";
				next.Direction = "unclear";
				next.Activity = "normal";
				next.Speed = "normal";
				next.Condition = "unclear";
			}
			else if (anyLoading && !anyFailed)
			{
				next.ContextStatus = "loading";
				next.Direction = "unclear";
				next.Activity = "normal";
				next.Speed = "normal";
				next.Condition = "unclear";
			}
			else
			{
				next.ContextStatus = "unavailable";
				next.Direction = "unclear";
				next.Activity = "normal";
				next.Speed = "normal";
				next.Condition = "unclear";
			}
		}

		private static string MapWireDirection(string value)
		{
			if (value == "up" || value == "down") return value;
			return "unclear";
		}

		private static string MapWireActivity(string value)
		{
			if (value == "quiet" || value == "very_active" || value == "normal") return value;
			return "normal";
		}

		private static string MapWireSpeed(string value)
		{
			if (value == "slow" || value == "fast" || value == "normal") return value;
			return "normal";
		}

		private static string MapWireCondition(string value)
		{
			if (value == "trending" || value == "ranging") return value;
			return "unclear";
		}

		private static void ApplyNeutralDecision(SnapshotState next)
		{
			if (string.Equals(next.ConnectionState, "offline", StringComparison.OrdinalIgnoreCase))
			{
				next.DecisionState = "offline";
				next.Headline = "BRIDGE OFFLINE";
				next.Explanation = "NinjaTrader connection is not connected.";
				next.WhatToWaitFor = new List<string>();
				next.Blockers = new List<string>();
				return;
			}

			if (!next.Configured || !next.Running)
			{
				next.DecisionState = "wait";
				next.Headline = "BRIDGE SETUP REQUIRED";
				next.Explanation = "Open New > MB EdgeGuard Bridge in NinjaTrader, select an instrument and account, then Start.";
				next.WhatToWaitFor = new List<string> { "Configure and start the MB EdgeGuard Bridge AddOn." };
				next.Blockers = new List<string>();
				return;
			}

			if (string.Equals(next.ContextStatus, "loading", StringComparison.OrdinalIgnoreCase))
			{
				next.DecisionState = "wait";
				next.Headline = "DATA LOADING";
				next.Explanation = "Historical market context is still being loaded from NinjaTrader.";
				next.WhatToWaitFor = new List<string> { "Wait for primary 1m, 5m, and 15m historical series to become healthy." };
				next.Blockers = new List<string>();
				return;
			}

			if (string.Equals(next.ContextStatus, "stale", StringComparison.OrdinalIgnoreCase))
			{
				next.DecisionState = "stale";
				next.Headline = "STALE DATA";
				next.Explanation = "BarsRequest real-time bar updates have stopped or fallen behind. Level 1 ticks alone do not refresh bar analytics.";
				next.WhatToWaitFor = new List<string>
				{
					"Confirm BarsRequest Update events in NinjaTrader Output / Technical Details",
					"Stop and Start the bridge if Update event count is not increasing"
				};
				next.Blockers = new List<string> { "Primary multi-timeframe series are stale." };
				return;
			}

			if (string.Equals(next.ContextStatus, "unavailable", StringComparison.OrdinalIgnoreCase))
			{
				next.DecisionState = "blocked";
				next.Headline = "ANALYTICS UNAVAILABLE";
				next.Explanation = "Required market context could not be calculated.";
				next.WhatToWaitFor = new List<string>
				{
					"Check NinjaTrader Output for BarsRequest errors",
					"Confirm exact instrument names and historical data access",
					"Use Refresh Status, then Stop and Start / Apply again"
				};
				next.Blockers = new List<string> { "Required primary multi-timeframe series are missing or in error." };
				return;
			}

			if (string.Equals(next.ContextStatus, "active", StringComparison.OrdinalIgnoreCase))
			{
				next.DecisionState = "wait";
				next.Headline = "CONTEXT ACTIVE";
				next.Explanation = "Multi-timeframe market context is observational only; research and guidance remain locked.";
				next.WhatToWaitFor = new List<string> { "Research validation and guidance remain locked; no trade decision is published." };
				next.Blockers = new List<string>();
				return;
			}

			next.DecisionState = "wait";
			next.Headline = "DATA LOADING";
			next.Explanation = "Historical market context is still being loaded from NinjaTrader.";
			next.WhatToWaitFor = new List<string> { "Wait for multi-timeframe bootstrap." };
			next.Blockers = new List<string>();
			// Never publish ready from NinjaTrader.
		}

		private void RunPipeLoop(CancellationToken token)
		{
			while (!token.IsCancellationRequested)
			{
				NamedPipeServerStream server = null;
				try
				{
					server = new NamedPipeServerStream(
						"MBEdgeGuard.Live.v1",
						PipeDirection.InOut,
						1,
						PipeTransmissionMode.Byte,
						PipeOptions.Asynchronous);

					lock (_stateGate)
						_server = server;

					server.WaitForConnection();
					lock (_stateGate)
					{
						_dashboardConnected = true;
						_latest.DashboardConnected = true;
					}

					ServeClient(server, token);
				}
				catch (OperationCanceledException)
				{
					break;
				}
				catch (IOException)
				{
					Thread.Sleep(250);
				}
				catch (Exception ex)
				{
					lock (_stateGate)
					{
						_lastError = ex.Message;
						_latest.LastError = ex.Message;
					}
					Thread.Sleep(1000);
				}
				finally
				{
					lock (_stateGate)
					{
						_dashboardConnected = false;
						_latest.DashboardConnected = false;
						_server = null;
					}
					try
					{
						if (server != null)
							server.Dispose();
					}
					catch
					{
					}
				}
			}
		}

		private void ServeClient(NamedPipeServerStream server, CancellationToken token)
		{
			int intervalMs = 200;
			lock (_stateGate)
				intervalMs = Math.Max(100, 1000 / Math.Max(1, _settings.SnapshotsPerSecond));

			EgOutboundPump pump = _outbound;
			if (pump == null)
			{
				pump = new EgOutboundPump();
				pump.Start();
				_outbound = pump;
			}
			pump.AttachStream(server);

			if (_execution != null)
			{
				_execution.Bind(_account, _instrument, pump, NextSequence);
				_execution.PublishAccountSnapshot();
			}

			// Initial full sync snapshot (replaceable slot, but published immediately on attach).
			PublishReplaceableSnapshot(true);

			Thread reader = new Thread(() => ReadHostCommands(server, token))
			{
				IsBackground = true,
				Name = "MBEdgeGuard.PipeReader"
			};
			reader.Start();

			DateTime lastHeartbeat = DateTime.UtcNow;
			DateTime lastSnapshot = DateTime.MinValue;
			DateTime lastWatchdogContextRefresh = DateTime.MinValue;

			while (!token.IsCancellationRequested && server.IsConnected)
			{
				DateTime now = DateTime.UtcNow;
				if ((now - lastSnapshot).TotalMilliseconds >= intervalMs)
				{
					PublishReplaceableSnapshot(false);
					lastSnapshot = now;
				}

				// BarsRequest.Update can stall across the CME daily halt (~2–3pm PT) while L1
				// ticks keep flowing. CatchUpLaggingSeries only runs inside GetSnapshotContext,
				// which previously required a BarsUpdate-driven ScheduleContextRefresh — so
				// completed-bar evals froze even though the dashboard stayed "live".
				// Force a coalesced context refresh every 2s from the pipe loop so forming
				// bars finalize and lagging series catch up off market-data time.
				if ((now - lastWatchdogContextRefresh).TotalSeconds >= 2.0)
				{
					ScheduleContextRefresh();
					lastWatchdogContextRefresh = now;
				}

				if ((now - lastHeartbeat).TotalSeconds >= 1.0)
				{
					string hb = string.Format(CultureInfo.InvariantCulture,
						"{{\"schemaVersion\":1,\"type\":\"heartbeat\",\"source\":\"ninjatrader\",\"sequence\":{0},\"sentAtUtc\":\"{1}\"}}",
						NextSequence(),
						DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
					pump.EnqueueReplaceable("heartbeat", "heartbeat", hb);
					lastHeartbeat = now;
				}

				if ((now - _lastHealthPublishUtc).TotalSeconds >= 2.0)
				{
					pump.EnqueueReplaceable("bridgeHealth", "bridgeHealth", pump.BuildHealthJson(NextSequence()));
					_lastHealthPublishUtc = now;
				}

				Thread.Sleep(25);
			}

			pump.DetachStream();
			try { reader.Join(500); } catch { }
		}

		private void ReadHostCommands(NamedPipeServerStream server, CancellationToken token)
		{
			var buffer = new byte[4096];
			var pending = new StringBuilder();
			while (!token.IsCancellationRequested && server != null && server.IsConnected)
			{
				try
				{
					IAsyncResult ar = server.BeginRead(buffer, 0, buffer.Length, null, null);
					WaitHandle handle = ar.AsyncWaitHandle;
					while (!token.IsCancellationRequested && !handle.WaitOne(100))
					{
						if (!server.IsConnected)
							return;
					}
					if (token.IsCancellationRequested)
						return;
					int read = server.EndRead(ar);
					if (read <= 0)
						return;

					pending.Append(Encoding.UTF8.GetString(buffer, 0, read));
					string all = pending.ToString();
					int newline;
					while ((newline = all.IndexOf('\n')) >= 0)
					{
						string line = all.Substring(0, newline).Trim('\r');
						all = all.Substring(newline + 1);
						if (line.Length > 0 && _execution != null)
							_execution.HandleInboundLine(line);
					}
					pending.Clear();
					pending.Append(all);
					if (pending.Length > 262144)
						pending.Clear();
				}
				catch (ObjectDisposedException)
				{
					return;
				}
				catch (IOException)
				{
					return;
				}
				catch
				{
					Thread.Sleep(50);
				}
			}
		}
	}

	internal sealed class BridgeSettings
	{
		public string InstrumentFullName = string.Empty;
		public string ConfirmationInstrumentFullName = string.Empty;
		public string AccountName = string.Empty;
		public string PipeName = "MBEdgeGuard.Live.v1";
		public int SnapshotsPerSecond = 5;
		public int HistoricalLookbackDays = 30;

		public bool IsConfigured
		{
			get
			{
				return !string.IsNullOrWhiteSpace(InstrumentFullName)
					&& !string.IsNullOrWhiteSpace(AccountName);
			}
		}

		public BridgeSettings Clone()
		{
			return new BridgeSettings
			{
				InstrumentFullName = InstrumentFullName,
				ConfirmationInstrumentFullName = ConfirmationInstrumentFullName,
				AccountName = AccountName,
				PipeName = PipeName,
				SnapshotsPerSecond = SnapshotsPerSecond,
				HistoricalLookbackDays = HistoricalLookbackDays
			};
		}

		public static string SettingsPath
		{
			get
			{
				string dir = Path.Combine(
					Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
					"MBEdgeGuard",
					"ninjatrader");
				Directory.CreateDirectory(dir);
				return Path.Combine(dir, "bridge-settings.txt");
			}
		}

		public static BridgeSettings LoadOrDefault()
		{
			BridgeSettings settings = new BridgeSettings();
			try
			{
				string path = SettingsPath;
				if (!File.Exists(path))
					return settings;

				foreach (string line in File.ReadAllLines(path))
				{
					if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith("#"))
						continue;
					int idx = line.IndexOf('=');
					if (idx <= 0)
						continue;
					string key = line.Substring(0, idx).Trim();
					string value = line.Substring(idx + 1).Trim();
					if (string.Equals(key, "InstrumentFullName", StringComparison.OrdinalIgnoreCase))
						settings.InstrumentFullName = value;
					else if (string.Equals(key, "ConfirmationInstrumentFullName", StringComparison.OrdinalIgnoreCase))
						settings.ConfirmationInstrumentFullName = value;
					else if (string.Equals(key, "AccountName", StringComparison.OrdinalIgnoreCase))
						settings.AccountName = value;
					else if (string.Equals(key, "PipeName", StringComparison.OrdinalIgnoreCase))
						settings.PipeName = string.IsNullOrWhiteSpace(value) ? "MBEdgeGuard.Live.v1" : value;
					else if (string.Equals(key, "SnapshotsPerSecond", StringComparison.OrdinalIgnoreCase))
					{
						int n;
						if (int.TryParse(value, out n))
							settings.SnapshotsPerSecond = Math.Max(1, Math.Min(10, n));
					}
					else if (string.Equals(key, "HistoricalLookbackDays", StringComparison.OrdinalIgnoreCase))
					{
						int n;
						if (int.TryParse(value, out n))
							settings.HistoricalLookbackDays = Math.Max(1, Math.Min(90, n));
					}
				}
			}
			catch
			{
			}
			return settings;
		}

		public void Save()
		{
			StringBuilder sb = new StringBuilder();
			sb.AppendLine("# MB EdgeGuard Bridge settings (non-sensitive)");
			sb.AppendLine("InstrumentFullName=" + InstrumentFullName);
			sb.AppendLine("ConfirmationInstrumentFullName=" + ConfirmationInstrumentFullName);
			sb.AppendLine("AccountName=" + AccountName);
			sb.AppendLine("PipeName=" + PipeName);
			sb.AppendLine("SnapshotsPerSecond=" + SnapshotsPerSecond.ToString(CultureInfo.InvariantCulture));
			sb.AppendLine("HistoricalLookbackDays=" + HistoricalLookbackDays.ToString(CultureInfo.InvariantCulture));
			File.WriteAllText(SettingsPath, sb.ToString());
		}
	}

	internal sealed class SnapshotState
	{
		public long Sequence;
		public DateTime SentAtUtc = DateTime.UtcNow;
		public string ConnectionState = "offline";
		public string Provider = "NinjaTrader";
		public string Instrument = string.Empty;
		public double? TickSize;
		public double? Last;
		public double? Bid;
		public double? Ask;
		public long? BidSize;
		public long? AskSize;
		public long? LastTradeVolume;
		public long? SessionVolume;
		public DateTime? MarketDataTimeUtc;
		public DateTime? BridgeReceiveUtc;
		public long LocalSequence;
		public bool DepthObserved;
		public string DepthSide;
		public string DepthOperation;
		public int? DepthLevel;
		public double? DepthPrice;
		public double? DepthSize;
		public DateTime? DepthReceiveUtc;
		public string DepthCapability = "NOT_OBSERVED";
		public string Direction = "unclear";
		public string Activity = "normal";
		public string Speed = "normal";
		public string Condition = "unclear";
		public string DecisionState = "wait";
		public string Headline = "BRIDGE SETUP REQUIRED";
		public string Explanation = "Open New > MB EdgeGuard Bridge in NinjaTrader to configure.";
		public List<string> WhatToWaitFor = new List<string>();
		public List<string> Blockers = new List<string>();
		public string AccountName = null;
		public string AccountProvider = null;
		public string AccountStatus = null;
		public string Position = "flat";
		public int Quantity;
		public double? AveragePrice;
		public double? UnrealizedPnl;
		public double? RealizedPnl;
		public int? WorkingOrderCount;
		public string LatestExecution = null;
		public double? BufferRemaining = null;
		public double? MaximumPlannedRisk = null;
		public int? SuggestedContracts = null;
		public bool Configured;
		public bool Running;
		public bool DashboardConnected;
		public bool InstrumentSubscribed;
		public bool AccountSubscribed;
		public string LastError = null;
		public string ContextStatus = "loading";
		public string ContextJson = null;

		public SnapshotState Clone()
		{
			return new SnapshotState
			{
				Sequence = Sequence,
				SentAtUtc = SentAtUtc,
				ConnectionState = ConnectionState,
				Provider = Provider,
				Instrument = Instrument,
				TickSize = TickSize,
				Last = Last,
				Bid = Bid,
				Ask = Ask,
				BidSize = BidSize,
				AskSize = AskSize,
				LastTradeVolume = LastTradeVolume,
				SessionVolume = SessionVolume,
				MarketDataTimeUtc = MarketDataTimeUtc,
				BridgeReceiveUtc = BridgeReceiveUtc,
				LocalSequence = LocalSequence,
				DepthObserved = DepthObserved,
				DepthSide = DepthSide,
				DepthOperation = DepthOperation,
				DepthLevel = DepthLevel,
				DepthPrice = DepthPrice,
				DepthSize = DepthSize,
				DepthReceiveUtc = DepthReceiveUtc,
				DepthCapability = DepthCapability,
				Direction = Direction,
				Activity = Activity,
				Speed = Speed,
				Condition = Condition,
				DecisionState = DecisionState,
				Headline = Headline,
				Explanation = Explanation,
				WhatToWaitFor = new List<string>(WhatToWaitFor),
				Blockers = new List<string>(Blockers),
				AccountName = AccountName,
				AccountProvider = AccountProvider,
				AccountStatus = AccountStatus,
				Position = Position,
				Quantity = Quantity,
				AveragePrice = AveragePrice,
				UnrealizedPnl = UnrealizedPnl,
				RealizedPnl = RealizedPnl,
				WorkingOrderCount = WorkingOrderCount,
				LatestExecution = LatestExecution,
				BufferRemaining = BufferRemaining,
				MaximumPlannedRisk = MaximumPlannedRisk,
				SuggestedContracts = SuggestedContracts,
				Configured = Configured,
				Running = Running,
				DashboardConnected = DashboardConnected,
				InstrumentSubscribed = InstrumentSubscribed,
				AccountSubscribed = AccountSubscribed,
				LastError = LastError,
				ContextStatus = ContextStatus,
				ContextJson = ContextJson
			};
		}

		public static SnapshotState CreateUnconfigured()
		{
			SnapshotState s = new SnapshotState();
			s.Configured = false;
			s.Running = false;
			s.DecisionState = "wait";
			s.Headline = "BRIDGE SETUP REQUIRED";
			s.Explanation = "Open New > MB EdgeGuard Bridge in NinjaTrader, select an instrument and account, then Start.";
			s.WhatToWaitFor = new List<string> { "Configure and start the MB EdgeGuard Bridge AddOn." };
			return s;
		}

		public static SnapshotState CreateSetupRequired(string error)
		{
			SnapshotState s = CreateUnconfigured();
			s.LastError = error;
			return s;
		}

		public static SnapshotState CreateStopped(BridgeSettings settings)
		{
			SnapshotState s = CreateUnconfigured();
			s.Configured = settings != null && settings.IsConfigured;
			s.Instrument = settings != null ? settings.InstrumentFullName : string.Empty;
			s.AccountName = settings != null ? settings.AccountName : null;
			s.Headline = "BRIDGE SETUP REQUIRED";
			s.Explanation = "Bridge publishing is stopped. Click Start in the MB EdgeGuard Bridge window to resume.";
			return s;
		}

		public string ToJson()
		{
			StringBuilder sb = new StringBuilder(1024);
			sb.Append("{\"schemaVersion\":1,\"type\":\"snapshot\",\"source\":\"ninjatrader\",");
			sb.Append("\"sequence\":").Append(Sequence).Append(',');
			sb.Append("\"sentAtUtc\":\"").Append(SentAtUtc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture)).Append("\",");
			sb.Append("\"connection\":{\"state\":\"").Append(Esc(ConnectionState)).Append("\",\"provider\":\"").Append(Esc(Provider)).Append("\"},");
			sb.Append("\"market\":{");
			sb.Append("\"instrument\":\"").Append(Esc(Instrument)).Append("\",");
			AppendNullableNumber(sb, "tickSize", TickSize);
			AppendNullableNumber(sb, "last", Last);
			AppendNullableNumber(sb, "bid", Bid);
			AppendNullableNumber(sb, "ask", Ask);
			AppendNullableLong(sb, "bidSize", BidSize);
			AppendNullableLong(sb, "askSize", AskSize);
			AppendNullableLong(sb, "lastTradeVolume", LastTradeVolume);
			AppendNullableLong(sb, "sessionVolume", SessionVolume);
			AppendNullableLong(sb, "localSequence", LocalSequence);
			if (MarketDataTimeUtc.HasValue)
				sb.Append("\"marketDataTimeUtc\":\"").Append(MarketDataTimeUtc.Value.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture)).Append("\",");
			else
				sb.Append("\"marketDataTimeUtc\":null,");
			if (BridgeReceiveUtc.HasValue)
				sb.Append("\"bridgeReceiveUtc\":\"").Append(BridgeReceiveUtc.Value.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture)).Append("\",");
			sb.Append("\"depthCapability\":\"").Append(Esc(DepthCapability ?? "NOT_OBSERVED")).Append("\",");
			if (DepthObserved)
			{
				sb.Append("\"depth\":{");
				sb.Append("\"side\":\"").Append(Esc(DepthSide)).Append("\",");
				sb.Append("\"operation\":\"").Append(Esc(DepthOperation)).Append("\",");
				if (DepthLevel.HasValue) sb.Append("\"level\":").Append(DepthLevel.Value).Append(',');
				AppendNullableNumber(sb, "price", DepthPrice);
				AppendNullableNumber(sb, "size", DepthSize);
				if (DepthReceiveUtc.HasValue)
					sb.Append("\"receiveUtc\":\"").Append(DepthReceiveUtc.Value.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture)).Append("\",");
				if (sb[sb.Length - 1] == ',') sb.Length--;
				sb.Append("},");
			}
			sb.Append("\"direction\":\"").Append(Esc(Direction)).Append("\",");
			sb.Append("\"activity\":\"").Append(Esc(Activity)).Append("\",");
			sb.Append("\"speed\":\"").Append(Esc(Speed)).Append("\",");
			sb.Append("\"condition\":\"").Append(Esc(Condition)).Append("\"},");
			sb.Append("\"decision\":{");
			sb.Append("\"state\":\"").Append(Esc(DecisionState)).Append("\",");
			sb.Append("\"headline\":\"").Append(Esc(Headline)).Append("\",");
			sb.Append("\"explanation\":\"").Append(Esc(Explanation)).Append("\",");
			sb.Append("\"whatToWaitFor\":").Append(ToJsonStringArray(WhatToWaitFor)).Append(',');
			sb.Append("\"blockers\":").Append(ToJsonStringArray(Blockers)).Append("},");
			sb.Append("\"risk\":{");
			AppendNullableString(sb, "accountName", AccountName);
			AppendNullableString(sb, "accountProvider", AccountProvider);
			AppendNullableString(sb, "accountStatus", AccountStatus);
			sb.Append("\"position\":\"").Append(Esc(Position)).Append("\",");
			sb.Append("\"quantity\":").Append(Quantity.ToString(CultureInfo.InvariantCulture)).Append(',');
			AppendNullableNumber(sb, "averagePrice", AveragePrice);
			AppendNullableNumber(sb, "unrealizedPnl", UnrealizedPnl);
			AppendNullableNumber(sb, "realizedPnl", RealizedPnl);
			AppendNullableInt(sb, "workingOrderCount", WorkingOrderCount);
			AppendNullableString(sb, "latestExecution", LatestExecution);
			AppendNullableNumber(sb, "bufferRemaining", BufferRemaining);
			AppendNullableNumber(sb, "maximumPlannedRisk", MaximumPlannedRisk);
			AppendNullableInt(sb, "suggestedContracts", SuggestedContracts, true);
			sb.Append("},");
			sb.Append("\"context\":");
			sb.Append(string.IsNullOrEmpty(ContextJson) ? "null" : ContextJson);
			sb.Append(',');
			sb.Append("\"bridge\":{");
			sb.Append("\"configured\":").Append(Configured ? "true" : "false").Append(',');
			sb.Append("\"running\":").Append(Running ? "true" : "false").Append(',');
			sb.Append("\"dashboardConnected\":").Append(DashboardConnected ? "true" : "false").Append(',');
			sb.Append("\"instrumentSubscribed\":").Append(InstrumentSubscribed ? "true" : "false").Append(',');
			sb.Append("\"accountSubscribed\":").Append(AccountSubscribed ? "true" : "false").Append(',');
			if (LastError == null)
				sb.Append("\"lastError\":null");
			else
				sb.Append("\"lastError\":\"").Append(Esc(LastError)).Append("\"");
			sb.Append("}}");
			return sb.ToString();
		}

		public static string ContextToJson(EgMultiTimeframeSnapshot context)
		{
			if (context == null)
				return "null";
			StringBuilder sb = new StringBuilder(1024);
			// Duplicate analyticsVersion key removed — single field from EgAnalyticsVersions / context.
			sb.Append("{\"analyticsVersion\":\"").Append(Esc(context.AnalyticsVersion ?? EgAnalyticsVersions.AnalyticsVersion)).Append("\",");
			sb.Append("\"strategyVersion\":\"").Append(Esc(EgAnalyticsVersions.StrategyVersion)).Append("\",");
			sb.Append("\"contextReady\":").Append(context.ContextReady ? "true" : "false").Append(',');
			sb.Append("\"contextReadyReason\":\"").Append(Esc(context.ContextReadyReason ?? string.Empty)).Append("\",");
			sb.Append("\"barsTimestampConvention\":\"").Append(Esc(context.BarsTimestampConvention ?? EgAnalyticsVersions.BarsTimestampConvention)).Append("\",");
			AppendNullableDate(sb, "effectiveMarketTimeUtc", context.EffectiveMarketTimeUtc);
			AppendNullableDate(sb, "analyticsCalculatedAtUtc", context.AnalyticsCalculatedAtUtc);
			sb.Append("\"seriesHealth\":{");
			sb.Append("\"m1\":\"").Append(HealthWire(context.M1Health)).Append("\",");
			sb.Append("\"m5\":\"").Append(HealthWire(context.M5Health)).Append("\",");
			sb.Append("\"m15\":\"").Append(HealthWire(context.M15Health)).Append("\",");
			sb.Append("\"confM1\":\"").Append(HealthWire(context.ConfirmationM1Health)).Append("\",");
			sb.Append("\"confM5\":\"").Append(HealthWire(context.ConfirmationM5Health)).Append("\"},");
			AppendNullableNumber(sb, "vwap", context.Vwap);
			AppendNullableNumber(sb, "atr1", context.Atr1);
			AppendNullableNumber(sb, "atr5", context.Atr5);
			AppendNullableNumber(sb, "atr15", context.Atr15);
			AppendNullableNumber(sb, "trendEfficiency", context.TrendEfficiency);
			AppendNullableNumber(sb, "relativeVolume", context.RelativeVolume);
			if (context.VwapCrossings.HasValue)
				sb.Append("\"vwapCrossings\":").Append(context.VwapCrossings.Value.ToString(CultureInfo.InvariantCulture)).Append(',');
			else
				sb.Append("\"vwapCrossings\":null,");
			sb.Append("\"vwapUnavailableReason\":\"").Append(Esc(context.VwapUnavailableReason ?? string.Empty)).Append("\",");
			sb.Append("\"atr1UnavailableReason\":\"").Append(Esc(context.Atr1UnavailableReason ?? string.Empty)).Append("\",");
			sb.Append("\"atr5UnavailableReason\":\"").Append(Esc(context.Atr5UnavailableReason ?? string.Empty)).Append("\",");
			sb.Append("\"atr15UnavailableReason\":\"").Append(Esc(context.Atr15UnavailableReason ?? string.Empty)).Append("\",");
			sb.Append("\"trendEfficiencyUnavailableReason\":\"").Append(Esc(context.TrendEfficiencyUnavailableReason ?? string.Empty)).Append("\",");
			sb.Append("\"relativeVolumeUnavailableReason\":\"").Append(Esc(context.RelativeVolumeUnavailableReason ?? string.Empty)).Append("\",");
			sb.Append("\"vwapCrossingsUnavailableReason\":\"").Append(Esc(context.VwapCrossingsUnavailableReason ?? string.Empty)).Append("\",");
			sb.Append("\"newsStatus\":\"unavailable\",");
			sb.Append("\"candidateObserved\":false,");
			sb.Append("\"validationStatus\":\"disabled\",");
			AppendNullableString(sb, "confirmationInstrument", context.ConfirmationInstrument);
			sb.Append("\"confirmationAgreement\":\"").Append(Esc(context.ConfirmationAgreement ?? "unavailable")).Append("\",");
			sb.Append("\"confirmationUnavailableReason\":\"").Append(Esc(context.ConfirmationUnavailableReason ?? string.Empty)).Append("\",");
			AppendNullableNumber(sb, "rangeHigh5m", context.RangeHigh5m);
			AppendNullableNumber(sb, "rangeLow5m", context.RangeLow5m);
			AppendNullableNumber(sb, "swingHigh5m", context.SwingHigh5m);
			AppendNullableNumber(sb, "swingLow5m", context.SwingLow5m);
			AppendNullableNumber(sb, "latestCompleted1mClose", context.LatestCompleted1mClose);
			AppendNullableNumber(sb, "latestCompleted1mHigh", context.LatestCompleted1mHigh);
			AppendNullableNumber(sb, "latestCompleted1mLow", context.LatestCompleted1mLow);
			AppendNullableDate(sb, "latestCompleted1mEndUtc", context.LatestCompleted1mEndUtc);
			AppendNullableNumber(sb, "latestCompletedConfirmation1mOpen", context.LatestCompletedConfirmation1mOpen);
			AppendNullableNumber(sb, "latestCompletedConfirmation1mHigh", context.LatestCompletedConfirmation1mHigh);
			AppendNullableNumber(sb, "latestCompletedConfirmation1mLow", context.LatestCompletedConfirmation1mLow);
			AppendNullableNumber(sb, "latestCompletedConfirmation1mClose", context.LatestCompletedConfirmation1mClose);
			AppendNullableDate(sb, "latestCompletedConfirmation1mEndUtc", context.LatestCompletedConfirmation1mEndUtc);
			AppendNullableNumber(sb, "pointValue", context.PointValue);
			sb.Append("\"series\":");
			sb.Append(SeriesDiagnosticsToJson(context.Series));
			sb.Append(',');
			sb.Append("\"diagnosticsErrors\":").Append(ToJsonStringArray(context.DiagnosticsErrors ?? new List<string>()));
			sb.Append('}');
			return sb.ToString();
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

		private static string SeriesDiagnosticsToJson(List<EgSeriesDiagnostics> series)
		{
			if (series == null || series.Count == 0)
				return "[]";
			StringBuilder sb = new StringBuilder();
			sb.Append('[');
			for (int i = 0; i < series.Count; i++)
			{
				if (i > 0) sb.Append(',');
				EgSeriesDiagnostics d = series[i];
				sb.Append('{');
				sb.Append("\"seriesKey\":\"").Append(Esc(d.SeriesKey)).Append("\",");
				sb.Append("\"instrumentFullName\":\"").Append(Esc(d.InstrumentFullName)).Append("\",");
				sb.Append("\"intervalType\":\"").Append(Esc(d.IntervalType)).Append("\",");
				sb.Append("\"intervalValue\":").Append(d.IntervalValue.ToString(CultureInfo.InvariantCulture)).Append(',');
				sb.Append("\"health\":\"").Append(Esc(d.Health)).Append("\",");
				sb.Append("\"barsLoaded\":").Append(d.BarsLoaded.ToString(CultureInfo.InvariantCulture)).Append(',');
				sb.Append("\"minimumBarsRequired\":").Append(d.MinimumBarsRequired.ToString(CultureInfo.InvariantCulture)).Append(',');
				sb.Append("\"analyticsReady\":").Append(d.AnalyticsReady ? "true" : "false").Append(',');
				AppendNullableDate(sb, "requestStartUtc", d.RequestStartUtc);
				AppendNullableDate(sb, "requestCompletedUtc", d.RequestCompletedUtc);
				AppendNullableDate(sb, "firstBarUtc", d.FirstBarUtc);
				AppendNullableDate(sb, "latestCompletedBarUtc", d.LatestCompletedBarUtc);
				AppendNullableNumber(sb, "latestCompletedOpen", d.LatestCompletedOpen);
				AppendNullableNumber(sb, "latestCompletedHigh", d.LatestCompletedHigh);
				AppendNullableNumber(sb, "latestCompletedLow", d.LatestCompletedLow);
				AppendNullableNumber(sb, "latestCompletedClose", d.LatestCompletedClose);
				AppendNullableDate(sb, "currentFormingStartUtc", d.CurrentFormingStartUtc);
				AppendNullableDate(sb, "currentFormingEndUtc", d.CurrentFormingEndUtc);
				AppendNullableDate(sb, "latestRealtimeUpdateUtc", d.LatestRealtimeUpdateUtc);
				AppendNullableDate(sb, "lastBarsUpdateEventUtc", d.LastBarsUpdateEventUtc);
				AppendNullableDate(sb, "effectiveMarketTimeUtc", d.EffectiveMarketTimeUtc);
				sb.Append("\"barsUpdateEventCount\":").Append(d.BarsUpdateEventCount.ToString(CultureInfo.InvariantCulture)).Append(',');
				sb.Append("\"updateHandlerAttached\":").Append(d.UpdateHandlerAttached ? "true" : "false").Append(',');
				sb.Append("\"requestAlive\":").Append(d.RequestAlive ? "true" : "false").Append(',');
				sb.Append("\"requestDisposed\":").Append(d.RequestDisposed ? "true" : "false").Append(',');
				sb.Append("\"staleThresholdMinutes\":").Append(d.StaleThresholdMinutes.ToString(CultureInfo.InvariantCulture)).Append(',');
				if (d.SeriesAgeMinutes.HasValue)
					sb.Append("\"seriesAgeMinutes\":").Append(d.SeriesAgeMinutes.Value.ToString("F2", CultureInfo.InvariantCulture)).Append(',');
				else
					sb.Append("\"seriesAgeMinutes\":null,");
				sb.Append("\"barsTimestampConvention\":\"").Append(Esc(d.BarsTimestampConvention ?? EgAnalyticsVersions.BarsTimestampConvention)).Append("\",");
				AppendNullableString(sb, "callbackErrorCode", d.CallbackErrorCode);
				AppendNullableString(sb, "callbackErrorMessage", d.CallbackErrorMessage);
				AppendNullableString(sb, "processingError", d.ProcessingError);
				AppendNullableString(sb, "staleReason", d.StaleReason);
				sb.Append("\"gapWarning\":");
				if (string.IsNullOrEmpty(d.GapWarning)) sb.Append("null");
				else sb.Append('"').Append(Esc(d.GapWarning)).Append('"');
				sb.Append('}');
			}
			sb.Append(']');
			return sb.ToString();
		}

		private static void AppendNullableDate(StringBuilder sb, string name, DateTime? value)
		{
			sb.Append('"').Append(name).Append("\":");
			if (value.HasValue)
				sb.Append('"').Append(value.Value.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture)).Append('"');
			else
				sb.Append("null");
			sb.Append(',');
		}

		private static void AppendNullableNumber(StringBuilder sb, string name, double? value)
		{
			sb.Append('"').Append(name).Append("\":");
			if (value.HasValue)
				sb.Append(value.Value.ToString(CultureInfo.InvariantCulture));
			else
				sb.Append("null");
			sb.Append(',');
		}

		private static void AppendNullableLong(StringBuilder sb, string name, long? value)
		{
			sb.Append('"').Append(name).Append("\":");
			if (value.HasValue)
				sb.Append(value.Value.ToString(CultureInfo.InvariantCulture));
			else
				sb.Append("null");
			sb.Append(',');
		}

		private static void AppendNullableInt(StringBuilder sb, string name, int? value, bool last = false)
		{
			sb.Append('"').Append(name).Append("\":");
			if (value.HasValue)
				sb.Append(value.Value.ToString(CultureInfo.InvariantCulture));
			else
				sb.Append("null");
			if (!last)
				sb.Append(',');
		}

		private static void AppendNullableString(StringBuilder sb, string name, string value)
		{
			sb.Append('"').Append(name).Append("\":");
			if (value == null)
				sb.Append("null");
			else
				sb.Append('"').Append(Esc(value)).Append('"');
			sb.Append(',');
		}

		private static string ToJsonStringArray(List<string> items)
		{
			if (items == null || items.Count == 0)
				return "[]";
			StringBuilder sb = new StringBuilder();
			sb.Append('[');
			for (int i = 0; i < items.Count; i++)
			{
				if (i > 0) sb.Append(',');
				sb.Append('"').Append(Esc(items[i])).Append('"');
			}
			sb.Append(']');
			return sb.ToString();
		}

		private static string Esc(string value)
		{
			if (string.IsNullOrEmpty(value))
				return string.Empty;
			return value
				.Replace("\\", "\\\\")
				.Replace("\"", "\\\"")
				.Replace("\r", "\\r")
				.Replace("\n", "\\n")
				.Replace("\t", "\\t");
		}
	}

	internal sealed class BridgeConfigWindow : Window
	{
		private readonly TextBox _instrumentBox;
		private readonly TextBox _confirmationInstrumentBox;
		private readonly AccountSelector _accountSelector;
		private readonly TextBlock _statusBlock;
		private readonly TextBlock _warningBlock;
		private readonly TextBlock _accountHintBlock;
		private Account _selectedAccount;
		private bool _cleanedUp;

		public BridgeConfigWindow()
		{
			Title = "MB EdgeGuard Bridge";
			Width = 480;
			Height = 520;
			WindowStartupLocation = WindowStartupLocation.CenterScreen;
			Background = new SolidColorBrush(Color.FromRgb(7, 9, 8));

			StackPanel root = new StackPanel { Margin = new Thickness(16) };

			_warningBlock = new TextBlock
			{
				Text = "MB EdgeGuard Bridge observes market data and may route orders only on Simulator-provider allowlisted SIM accounts (e.g. Sim101). Live/Playback accounts are rejected.",
				Foreground = new SolidColorBrush(Color.FromRgb(242, 199, 92)),
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0, 0, 0, 12)
			};
			root.Children.Add(_warningBlock);

			root.Children.Add(Label("Instrument (exact NinjaTrader full name)"));
			_instrumentBox = new TextBox { Margin = new Thickness(0, 0, 0, 8) };
			_instrumentBox.ToolTip = "Example format only: MNQ 09-26";
			root.Children.Add(_instrumentBox);

			root.Children.Add(Label("Confirmation instrument (optional; exact full name)"));
			_confirmationInstrumentBox = new TextBox { Margin = new Thickness(0, 0, 0, 8) };
			_confirmationInstrumentBox.ToolTip = "Example format only: ES 09-26 — leave blank if unused";
			root.Children.Add(_confirmationInstrumentBox);

			root.Children.Add(Label("Account"));
			_accountSelector = new AccountSelector
			{
				Height = 28,
				Margin = new Thickness(0, 0, 0, 4)
			};
			_accountSelector.SelectionChanged += OnAccountSelectionChanged;
			root.Children.Add(_accountSelector);

			_accountHintBlock = new TextBlock
			{
				Foreground = new SolidColorBrush(Color.FromRgb(164, 173, 168)),
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0, 0, 0, 8),
				FontSize = 12
			};
			root.Children.Add(_accountHintBlock);

			StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 12) };
			Button start = new Button { Content = "Start / Apply", Width = 120, Margin = new Thickness(0, 0, 8, 0) };
			start.Click += OnStart;
			Button stop = new Button { Content = "Stop", Width = 80, Margin = new Thickness(0, 0, 8, 0) };
			stop.Click += OnStop;
			Button refresh = new Button { Content = "Refresh status", Width = 120 };
			refresh.Click += (s, e) => UpdateStatus();
			buttons.Children.Add(start);
			buttons.Children.Add(stop);
			buttons.Children.Add(refresh);
			root.Children.Add(buttons);

			_statusBlock = new TextBlock
			{
				Foreground = Brushes.White,
				TextWrapping = TextWrapping.Wrap,
				FontFamily = new FontFamily("Consolas")
			};
			root.Children.Add(_statusBlock);

			Content = new ScrollViewer { Content = root };

			BridgeSettings settings = BridgeRuntime.Instance.Settings;
			_instrumentBox.Text = settings.InstrumentFullName;
			_confirmationInstrumentBox.Text = settings.ConfirmationInstrumentFullName;
			TryRestoreSavedAccount(settings);

			Closed += (s, e) => CleanupSafely();
			UpdateStatus();
		}

		private static TextBlock Label(string text)
		{
			return new TextBlock
			{
				Text = text,
				Foreground = new SolidColorBrush(Color.FromRgb(164, 173, 168)),
				Margin = new Thickness(0, 0, 0, 4)
			};
		}

		private void TryRestoreSavedAccount(BridgeSettings settings)
		{
			_accountHintBlock.Text = string.Empty;
			if (settings == null || string.IsNullOrWhiteSpace(settings.AccountName))
				return;

			Account restored = BridgeRuntime.FindAccount(settings.AccountName);
			if (restored != null)
			{
				_accountSelector.SelectedAccount = restored;
				_selectedAccount = restored;
				_accountHintBlock.Text = string.Empty;
				return;
			}

			// Leave selector unselected; non-fatal guidance only.
			_selectedAccount = null;
			_accountHintBlock.Text = "Saved account \"" + settings.AccountName
				+ "\" is not available right now. Please select an account from the Account dropdown.";
		}

		private void OnAccountSelectionChanged(object sender, SelectionChangedEventArgs e)
		{
			Account account = _accountSelector != null ? _accountSelector.SelectedAccount : null;
			_selectedAccount = account;
			if (account != null)
				_accountHintBlock.Text = string.Empty;
			UpdateStatus();
		}

		private void OnStart(object sender, RoutedEventArgs e)
		{
			string instrument = (_instrumentBox.Text ?? string.Empty).Trim();
			if (string.IsNullOrWhiteSpace(instrument))
			{
				MessageBox.Show(this, "Enter an exact NinjaTrader instrument full name.", "MB EdgeGuard Bridge");
				return;
			}

			Account account = _accountSelector != null ? _accountSelector.SelectedAccount : null;
			if (account == null)
			{
				MessageBox.Show(this, "Please select an account from the Account dropdown.", "MB EdgeGuard Bridge");
				UpdateStatus();
				return;
			}

			_selectedAccount = account;

			Instrument found = Instrument.GetInstrument(instrument);
			if (found == null)
			{
				MessageBox.Show(this, "Instrument cannot be found: " + instrument, "MB EdgeGuard Bridge");
				UpdateStatus();
				return;
			}

			BridgeRuntime.Instance.EnsureStarted();
			string confirmation = (_confirmationInstrumentBox.Text ?? string.Empty).Trim();
			string error = BridgeRuntime.Instance.ApplyAndStart(found.FullName, account.Name, 5, confirmation);
			if (error != null)
				MessageBox.Show(this, error, "MB EdgeGuard Bridge");

			// Keep the same Account object selected after apply/status refresh.
			if (_accountSelector != null && _accountSelector.SelectedAccount != account)
				_accountSelector.SelectedAccount = account;
			_selectedAccount = account;
			_accountHintBlock.Text = string.Empty;
			UpdateStatus();
		}

		private void OnStop(object sender, RoutedEventArgs e)
		{
			BridgeRuntime.Instance.StopPublishing();
			UpdateStatus();
		}

		private void UpdateStatus()
		{
			SnapshotState snap = BridgeRuntime.Instance.LatestSnapshot;
			BridgeSettings settings = BridgeRuntime.Instance.Settings;

			string accountDisplay = "(not set)";
			Account selected = _accountSelector != null ? _accountSelector.SelectedAccount : null;
			if (selected == null)
				selected = _selectedAccount;
			if (selected != null && !string.IsNullOrEmpty(selected.Name))
				accountDisplay = selected.Name;
			else if (!string.IsNullOrEmpty(settings.AccountName))
				accountDisplay = settings.AccountName;

			StringBuilder sb = new StringBuilder();
			sb.AppendLine("Bridge: " + (snap.Running ? "running" : "stopped"));
			sb.AppendLine("Dashboard pipe: " + (snap.DashboardConnected ? "connected" : "disconnected"));
			sb.AppendLine("Last snapshot sent: " + snap.SentAtUtc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture));
			sb.AppendLine("Instrument: " + (string.IsNullOrEmpty(settings.InstrumentFullName) ? "(not set)" : settings.InstrumentFullName));
			sb.AppendLine("Confirmation: " + (string.IsNullOrEmpty(settings.ConfirmationInstrumentFullName) ? "(not set)" : settings.ConfirmationInstrumentFullName));
			sb.AppendLine("Account: " + accountDisplay);
			sb.AppendLine("Provider: " + snap.Provider);
			sb.AppendLine("Context: " + (string.IsNullOrEmpty(snap.ContextStatus) ? "n/a" : snap.ContextStatus));
			sb.AppendLine("Decision: " + snap.Headline);
			sb.AppendLine("Last market update: " + (snap.MarketDataTimeUtc.HasValue ? snap.MarketDataTimeUtc.Value.ToString("o") : "n/a"));
			sb.AppendLine("Last price: " + (snap.Last.HasValue ? snap.Last.Value.ToString(CultureInfo.InvariantCulture) : "n/a"));
			sb.AppendLine(BridgeRuntime.Instance.GetMultiTimeframeStatusSummary());
			sb.AppendLine("Error: " + (string.IsNullOrEmpty(snap.LastError) ? "(none)" : snap.LastError));
			_statusBlock.Text = sb.ToString();
		}

		/// <summary>
		/// Disposes AccountSelector per NinjaTrader lifecycle. Safe to call more than once.
		/// </summary>
		public void CleanupSafely()
		{
			if (_cleanedUp)
				return;

			_cleanedUp = true;

			try
			{
				if (_accountSelector != null)
				{
					_accountSelector.SelectionChanged -= OnAccountSelectionChanged;
					_accountSelector.Cleanup();
				}
			}
			catch
			{
				// Avoid throwing during NinjaScript recompilation / shutdown.
			}

			_selectedAccount = null;
		}
	}
}
