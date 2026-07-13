import { useEffect, useMemo, useState } from 'react';
import { HostBridge } from './bridge/hostBridge';
import { AccountCard } from './components/AccountCard';
import { DecisionCard, decisionFromSnapshot } from './components/DecisionCard';
import { Header } from './components/Header';
import { LiveMarketCard } from './components/LiveMarketCard';
import { MarketCards } from './components/MarketCards';
import { ResearchView } from './components/ResearchView';
import { SessionHistoryView } from './components/SessionHistoryView';
import { SessionLog } from './components/SessionLog';
import { SettingsView } from './components/SettingsView';
import { Sidebar, type NavId } from './components/Sidebar';
import { TechnicalDetails } from './components/TechnicalDetails';
import type { AppSettings, HostEnvelope, SessionLogEntry, Snapshot } from './protocol/schema';
import { loadSettings, saveSettings } from './protocol/settings';
import styles from './styles/App.module.css';

const APP_VERSION = '0.3.0';

export default function App() {
  const [nav, setNav] = useState<NavId>('overview');
  const [settings, setSettings] = useState<AppSettings>(() => loadSettings());
  const [envelope, setEnvelope] = useState<HostEnvelope | null>(null);
  const [snapshot, setSnapshot] = useState<Snapshot | null>(null);
  const [logs, setLogs] = useState<SessionLogEntry[]>([]);

  useEffect(() => {
    const bridge = new HostBridge(
      (nextEnvelope, nextSnapshot) => {
        setEnvelope(nextEnvelope);
        if (nextEnvelope.effectiveConnectionState === 'offline') {
          setSnapshot(null);
        } else if (nextSnapshot) {
          setSnapshot(nextSnapshot);
        }
      },
      (entry) => {
        setLogs((prev) => [entry, ...prev].slice(0, 100));
      },
    );

    bridge.start();
    bridge.postSettings(settings);

    if (!window.chrome?.webview) {
      setLogs((prev) => [
        {
          id: 'boot',
          at: new Date().toISOString(),
          type: 'info',
          message: 'Running outside WebView2 — waiting for host bridge messages.',
        },
        ...prev,
      ]);
    }

    return () => bridge.stop();
    // intentionally mount once
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  useEffect(() => {
    saveSettings(settings);
    window.chrome?.webview?.postMessage({
      type: 'settings',
      beginnerMode: settings.beginnerMode,
      staleThresholdMs: settings.staleThresholdMs,
      selectedInstrument: settings.selectedInstrument,
      confirmationInstrument: settings.confirmationInstrument,
      showTechnicalDetails: settings.showTechnicalDetails,
      humanReviewedResearch: settings.humanReviewedResearch,
      evidenceGuidanceEnabled: settings.evidenceGuidanceEnabled,
      researchReportJson: settings.researchReportJson || undefined,
      newsCalendarCsv: settings.newsCalendarCsv || undefined,
      riskProfileJson: settings.riskProfileJson || undefined,
    });
  }, [settings]);

  const connectionState = envelope?.effectiveConnectionState ?? 'offline';
  const dataAgeMs = envelope?.dataAgeMs ?? null;
  const source = snapshot?.source ?? null;
  const instrument =
    snapshot?.market.instrument ?? settings.selectedInstrument ?? 'MNQ DEMO';

  const decision = useMemo(
    () => decisionFromSnapshot(snapshot, connectionState),
    [snapshot, connectionState],
  );

  const guidanceEnabled =
    connectionState === 'live' &&
    (decision.state === 'ready' || decision.state === 'wait' || decision.state === 'blocked');

  const showOverview = nav === 'overview';
  const showCoach = nav === 'coach' || nav === 'overview';
  const showProtection = nav === 'protection' || nav === 'overview';
  const showHistory = nav === 'history';

  return (
    <div className={styles.appShell}>
      <Sidebar
        active={nav}
        onNavigate={setNav}
        connectionState={connectionState}
        instrument={instrument}
        version={APP_VERSION}
        source={source}
      />
      <div className={styles.mainColumn}>
        <Header
          instrument={instrument}
          connectionState={connectionState}
          dataAgeMs={dataAgeMs}
          source={source}
          beginnerMode={settings.beginnerMode}
          onToggleMode={() =>
            setSettings((s) => ({ ...s, beginnerMode: !s.beginnerMode }))
          }
          onOpenSettings={() => setNav('settings')}
        />

        <main className={styles.content}>
          {nav === 'settings' ? (
            <SettingsView settings={settings} onChange={setSettings} />
          ) : nav === 'research' ? (
            <ResearchView
              settings={settings}
              onChange={setSettings}
              snapshot={snapshot}
              appVersion="0.3.0"
              sourceLabel={
                source === 'ninjatrader'
                  ? 'NINJATRADER DATA'
                  : source === 'mock'
                    ? 'DEMO DATA'
                    : 'NO DATA'
              }
              validationStatus={snapshot?.context?.validationStatus}
            />
          ) : showHistory ? (
            <SessionHistoryView snapshot={snapshot} logEntries={logs} />
          ) : (
            <>
              {showCoach && (
                <DecisionCard
                  {...decision}
                  dataAgeMs={dataAgeMs}
                  guidanceEnabled={guidanceEnabled}
                />
              )}

              <div className={styles.contentGrid}>
                <div className={styles.stack}>
                  {showOverview && (
                    <MarketCards
                      market={snapshot?.market ?? null}
                      source={source}
                      beginnerMode={settings.beginnerMode}
                      context={snapshot?.context}
                    />
                  )}
                  {showCoach && source === 'ninjatrader' && (
                    <LiveMarketCard market={snapshot?.market ?? null} />
                  )}
                  {showCoach && (
                    <TechnicalDetails
                      snapshot={snapshot}
                      connectionState={connectionState}
                      dataAgeMs={dataAgeMs}
                      defaultOpen={settings.showTechnicalDetails || nav === 'coach'}
                      advanced={!settings.beginnerMode || nav === 'coach'}
                    />
                  )}
                </div>
                <div className={styles.stack}>
                  {showProtection && (
                    <AccountCard
                      risk={snapshot?.risk ?? null}
                      source={source}
                      configured={snapshot?.bridge?.configured}
                    />
                  )}
                  {showOverview && <SessionLog entries={logs} />}
                </div>
              </div>
            </>
          )}
        </main>
      </div>
    </div>
  );
}
