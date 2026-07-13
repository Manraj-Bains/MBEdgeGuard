import { useMemo, useState } from 'react';
import type { Snapshot } from '../protocol/schema';
import styles from './SettingsView.module.css';

const STORAGE_KEY = 'mbedgeguard.metricValidation.v1';

type CheckStatus = 'not_checked' | 'pass' | 'fail';

interface MetricRow {
  id: string;
  label: string;
  edgeGuardValue: string;
  ninjaTraderValue: string;
  difference: string;
  tolerance: string;
  status: CheckStatus;
  notes: string;
}

interface ChecklistItem {
  id: string;
  label: string;
  checked: boolean;
}

interface MetricValidationState {
  rows: MetricRow[];
  checklist: ChecklistItem[];
  notes: string;
  updatedAtUtc: string;
}

function seriesField(snapshot: Snapshot | null, key: string, field: 'latestCompletedBarUtc' | 'currentFormingEndUtc' | 'currentFormingStartUtc') {
  const series = snapshot?.context?.series?.find((s) => s.seriesKey === key);
  return series?.[field] ?? '—';
}

function buildDefaultRows(snapshot: Snapshot | null): MetricRow[] {
  const ctx = snapshot?.context;
  const metrics: Array<{ id: string; label: string; value: string }> = [
    { id: 'effectiveMarket', label: 'Effective market timestamp', value: ctx?.effectiveMarketTimeUtc ?? snapshot?.market?.marketDataTimeUtc ?? '—' },
    { id: 'analyticsAt', label: 'Analytics calculation timestamp', value: ctx?.analyticsCalculatedAtUtc ?? '—' },
    { id: 'p1mCompleted', label: 'Latest completed primary 1m', value: seriesField(snapshot, 'primary1m', 'latestCompletedBarUtc') },
    { id: 'p1mForming', label: 'Current forming primary 1m (end)', value: seriesField(snapshot, 'primary1m', 'currentFormingEndUtc') },
    { id: 'p5mCompleted', label: 'Latest completed primary 5m', value: seriesField(snapshot, 'primary5m', 'latestCompletedBarUtc') },
    { id: 'p5mForming', label: 'Current forming primary 5m (end)', value: seriesField(snapshot, 'primary5m', 'currentFormingEndUtc') },
    { id: 'p15mCompleted', label: 'Latest completed primary 15m', value: seriesField(snapshot, 'primary15m', 'latestCompletedBarUtc') },
    { id: 'p15mForming', label: 'Current forming primary 15m (end)', value: seriesField(snapshot, 'primary15m', 'currentFormingEndUtc') },
    { id: 'c1mCompleted', label: 'Latest completed confirmation 1m', value: seriesField(snapshot, 'confirmation1m', 'latestCompletedBarUtc') },
    { id: 'c5mCompleted', label: 'Latest completed confirmation 5m', value: seriesField(snapshot, 'confirmation5m', 'latestCompletedBarUtc') },
    { id: 'vwap', label: 'Bar VWAP', value: ctx?.vwap != null ? String(ctx.vwap) : '—' },
    { id: 'atr1', label: 'ATR 1m', value: ctx?.atr1 != null ? String(ctx.atr1) : '—' },
    { id: 'atr5', label: 'ATR 5m', value: ctx?.atr5 != null ? String(ctx.atr5) : '—' },
    { id: 'atr15', label: 'ATR 15m', value: ctx?.atr15 != null ? String(ctx.atr15) : '—' },
    { id: 'trendEff', label: 'Trend efficiency', value: ctx?.trendEfficiency != null ? String(ctx.trendEfficiency) : '—' },
    { id: 'vwapX', label: 'VWAP crossings', value: ctx?.vwapCrossings != null ? String(ctx.vwapCrossings) : '—' },
    { id: 'direction', label: 'Direction', value: snapshot?.market?.direction ?? '—' },
    { id: 'condition', label: 'Condition', value: snapshot?.market?.condition ?? '—' },
    { id: 'convention', label: 'Bar timestamp convention', value: ctx?.barsTimestampConvention ?? 'CloseTime' },
    { id: 'analyticsVer', label: 'Analytics version', value: ctx?.analyticsVersion ?? 'analytics-1.1.0' },
  ];

  return metrics.map((m) => ({
    id: m.id,
    label: m.label,
    edgeGuardValue: m.value,
    ninjaTraderValue: '',
    difference: '',
    tolerance: '',
    status: 'not_checked',
    notes: '',
  }));
}

const DEFAULT_CHECKLIST: ChecklistItem[] = [
  { id: 'ts1m', label: 'Primary 1m timestamps checked', checked: false },
  { id: 'ts5m', label: 'Primary 5m timestamps checked', checked: false },
  { id: 'ts15m', label: 'Primary 15m timestamps checked', checked: false },
  { id: 'vwap', label: 'VWAP checked', checked: false },
  { id: 'atr1', label: 'ATR 1m checked', checked: false },
  { id: 'atr5', label: 'ATR 5m checked', checked: false },
  { id: 'atr15', label: 'ATR 15m checked', checked: false },
  { id: 'session', label: 'Session reset checked', checked: false },
  { id: 'overnight', label: 'Overnight/session levels checked', checked: false },
  { id: 'confirmation', label: 'Confirmation checked', checked: false },
  { id: 'dst', label: 'DST/session timezone checked', checked: false },
];

function loadState(snapshot: Snapshot | null): MetricValidationState {
  try {
    const raw = localStorage.getItem(STORAGE_KEY);
    if (raw) {
      const parsed = JSON.parse(raw) as MetricValidationState;
      const fresh = buildDefaultRows(snapshot);
      const merged = fresh.map((row) => {
        const prev = parsed.rows?.find((r) => r.id === row.id);
        return prev
          ? {
              ...row,
              ninjaTraderValue: prev.ninjaTraderValue,
              difference: prev.difference,
              tolerance: prev.tolerance,
              status: prev.status,
              notes: prev.notes,
            }
          : row;
      });
      return {
        rows: merged,
        checklist: DEFAULT_CHECKLIST.map((c) => ({
          ...c,
          checked: parsed.checklist?.find((x) => x.id === c.id)?.checked ?? false,
        })),
        notes: parsed.notes ?? '',
        updatedAtUtc: parsed.updatedAtUtc ?? new Date().toISOString(),
      };
    }
  } catch {
    /* ignore corrupt local storage */
  }
  return {
    rows: buildDefaultRows(snapshot),
    checklist: DEFAULT_CHECKLIST,
    notes: '',
    updatedAtUtc: new Date().toISOString(),
  };
}

function persist(state: MetricValidationState) {
  localStorage.setItem(STORAGE_KEY, JSON.stringify(state));
}

interface MetricValidationPanelProps {
  snapshot: Snapshot | null;
  appVersion: string;
}

export function MetricValidationPanel({ snapshot, appVersion }: MetricValidationPanelProps) {
  const [state, setState] = useState<MetricValidationState>(() => loadState(snapshot));

  const refreshedRows = useMemo(() => buildDefaultRows(snapshot), [snapshot]);

  const syncEdgeGuardValues = () => {
    setState((prev) => {
      const next = {
        ...prev,
        rows: prev.rows.map((row) => {
          const fresh = refreshedRows.find((r) => r.id === row.id);
          return fresh ? { ...row, edgeGuardValue: fresh.edgeGuardValue } : row;
        }),
        updatedAtUtc: new Date().toISOString(),
      };
      persist(next);
      return next;
    });
  };

  const updateRow = (id: string, patch: Partial<MetricRow>) => {
    setState((prev) => {
      const next = {
        ...prev,
        rows: prev.rows.map((r) => (r.id === id ? { ...r, ...patch } : r)),
        updatedAtUtc: new Date().toISOString(),
      };
      persist(next);
      return next;
    });
  };

  const toggleCheck = (id: string) => {
    setState((prev) => {
      const next = {
        ...prev,
        checklist: prev.checklist.map((c) => (c.id === id ? { ...c, checked: !c.checked } : c)),
        updatedAtUtc: new Date().toISOString(),
      };
      persist(next);
      return next;
    });
  };

  const exportReport = () => {
    const report = {
      schemaVersion: 1,
      type: 'metric-validation-report',
      appVersion,
      bridgeVersion: snapshot?.source === 'ninjatrader' ? 'MBEdgeGuardBridge' : snapshot?.source ?? 'unknown',
      analyticsVersion: snapshot?.context?.analyticsVersion ?? 'analytics-1.1.0',
      instrument: snapshot?.market?.instrument ?? null,
      confirmationInstrument: snapshot?.context?.confirmationInstrument ?? null,
      barsTimestampConvention: snapshot?.context?.barsTimestampConvention ?? 'CloseTime',
      effectiveMarketTimeUtc: snapshot?.context?.effectiveMarketTimeUtc ?? null,
      analyticsCalculatedAtUtc: snapshot?.context?.analyticsCalculatedAtUtc ?? null,
      exportedAtUtc: new Date().toISOString(),
      displayedValues: Object.fromEntries(state.rows.map((r) => [r.id, r.edgeGuardValue])),
      manualComparisons: state.rows,
      checklist: state.checklist,
      notes: state.notes,
      autoPass: false,
      disclaimer:
        'Manual comparison only. No automatic pass. Profitability is not established. NinjaTrader runtime verification remains required.',
    };
    const blob = new Blob([JSON.stringify(report, null, 2)], { type: 'application/json' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = `edgeguard-metric-validation-${new Date().toISOString().replace(/[:.]/g, '-')}.json`;
    a.click();
    URL.revokeObjectURL(url);
  };

  return (
    <section className={styles.panel} aria-label="Metric Validation" style={{ marginTop: '1.5rem' }}>
      <h3 className={styles.title}>Metric Validation</h3>
      <p className={styles.sub}>
        Compare EdgeGuard values to NinjaTrader manually. Missing comparisons stay{' '}
        <strong>not checked</strong> — nothing auto-passes.
      </p>

      <div className={styles.row}>
        <button type="button" className={styles.button} onClick={syncEdgeGuardValues}>
          Refresh EdgeGuard values
        </button>
        <button type="button" className={styles.button} onClick={exportReport}>
          Export local JSON report
        </button>
      </div>

      <div style={{ overflowX: 'auto' }}>
        <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: '0.85rem' }}>
          <thead>
            <tr>
              <th align="left">Metric</th>
              <th align="left">EdgeGuard</th>
              <th align="left">NinjaTrader ref</th>
              <th align="left">Diff</th>
              <th align="left">Tolerance</th>
              <th align="left">Status</th>
              <th align="left">Notes</th>
            </tr>
          </thead>
          <tbody>
            {state.rows.map((row) => (
              <tr key={row.id}>
                <td>{row.label}</td>
                <td>
                  <code>{row.edgeGuardValue}</code>
                </td>
                <td>
                  <input
                    aria-label={`${row.label} NinjaTrader reference`}
                    value={row.ninjaTraderValue}
                    onChange={(e) => updateRow(row.id, { ninjaTraderValue: e.target.value })}
                  />
                </td>
                <td>
                  <input
                    aria-label={`${row.label} difference`}
                    value={row.difference}
                    onChange={(e) => updateRow(row.id, { difference: e.target.value })}
                  />
                </td>
                <td>
                  <input
                    aria-label={`${row.label} tolerance`}
                    value={row.tolerance}
                    onChange={(e) => updateRow(row.id, { tolerance: e.target.value })}
                  />
                </td>
                <td>
                  <select
                    aria-label={`${row.label} status`}
                    value={row.status}
                    onChange={(e) => updateRow(row.id, { status: e.target.value as CheckStatus })}
                  >
                    <option value="not_checked">not checked</option>
                    <option value="pass">pass</option>
                    <option value="fail">fail</option>
                  </select>
                </td>
                <td>
                  <input
                    aria-label={`${row.label} notes`}
                    value={row.notes}
                    onChange={(e) => updateRow(row.id, { notes: e.target.value })}
                  />
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <h4 className={styles.label} style={{ marginTop: '1rem' }}>
        Validation checklist
      </h4>
      <ul style={{ listStyle: 'none', padding: 0 }}>
        {state.checklist.map((item) => (
          <li key={item.id} className={styles.row}>
            <label>
              <input
                type="checkbox"
                checked={item.checked}
                onChange={() => toggleCheck(item.id)}
                aria-label={item.label}
              />{' '}
              {item.label}
            </label>
          </li>
        ))}
      </ul>

      <label className={styles.row}>
        <div className={styles.label}>Session notes</div>
      </label>
      <textarea
        className={styles.textarea}
        rows={3}
        value={state.notes}
        onChange={(e) => {
          const next = { ...state, notes: e.target.value, updatedAtUtc: new Date().toISOString() };
          persist(next);
          setState(next);
        }}
        aria-label="Metric validation notes"
      />
    </section>
  );
}
