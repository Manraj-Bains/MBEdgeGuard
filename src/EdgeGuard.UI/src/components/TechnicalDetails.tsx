import type { Snapshot } from '../protocol/schema';
import styles from './TechnicalDetails.module.css';

interface TechnicalDetailsProps {
  snapshot: Snapshot | null;
  connectionState: string;
  dataAgeMs: number | null;
  defaultOpen?: boolean;
  advanced?: boolean;
}

function fmt(value: number | null | undefined): string {
  if (value === null || value === undefined) {
    return '—';
  }
  return value.toFixed(2);
}

export function TechnicalDetails({
  snapshot,
  connectionState,
  dataAgeMs,
  defaultOpen = false,
  advanced = false,
}: TechnicalDetailsProps) {
  const ctx = snapshot?.context;
  const items: { label: string; value: string }[] = [
    { label: 'Last', value: snapshot ? fmt(snapshot.market.last) : '—' },
    { label: 'Bid', value: snapshot ? fmt(snapshot.market.bid) : '—' },
    { label: 'Ask', value: snapshot ? fmt(snapshot.market.ask) : '—' },
    {
      label: 'Session volume',
      value:
        snapshot?.market.sessionVolume == null
          ? '—'
          : snapshot.market.sessionVolume.toLocaleString(),
    },
    { label: 'Sequence', value: snapshot ? String(snapshot.sequence) : '—' },
    { label: 'Source', value: snapshot?.source ?? '—' },
    { label: 'Source timestamp', value: snapshot?.sentAtUtc ?? '—' },
    { label: 'Data age', value: dataAgeMs == null ? '—' : `${dataAgeMs} ms` },
    { label: 'Connection state', value: connectionState },
    { label: 'Provider', value: snapshot?.connection.provider ?? '—' },
  ];

  if (advanced || ctx) {
    items.push(
      { label: 'Bar VWAP', value: fmt(ctx?.vwap ?? null) },
      { label: 'ATR 1m', value: fmt(ctx?.atr1 ?? null) },
      { label: 'ATR 5m', value: fmt(ctx?.atr5 ?? null) },
      { label: 'ATR 15m', value: fmt(ctx?.atr15 ?? null) },
      { label: 'Trend efficiency', value: fmt(ctx?.trendEfficiency ?? null) },
      { label: 'Relative volume', value: fmt(ctx?.relativeVolume ?? null) },
      {
        label: 'VWAP crossings',
        value: ctx?.vwapCrossings == null ? '—' : String(ctx.vwapCrossings),
      },
      { label: 'News status', value: ctx?.newsStatus ?? '—' },
      {
        label: 'Series health 1/5/15',
        value: ctx?.seriesHealth
          ? `${ctx.seriesHealth.m1 ?? '—'}/${ctx.seriesHealth.m5 ?? '—'}/${ctx.seriesHealth.m15 ?? '—'}`
          : '—',
      },
      {
        label: 'Confirmation',
        value: `${ctx?.confirmationInstrument ?? '—'} (${ctx?.confirmationAgreement ?? '—'})`,
      },
      { label: 'Validation', value: ctx?.validationStatus ?? '—' },
      { label: 'Analytics version', value: ctx?.analyticsVersion ?? '—' },
    );
  }

  return (
    <details className={styles.section} open={defaultOpen || advanced}>
      <summary className={styles.summary}>
        {advanced ? 'Advanced market evidence' : 'Technical details'}
      </summary>
      <div className={styles.body}>
        {items.map((item) => (
          <div className={styles.item} key={item.label}>
            <span className={styles.label}>{item.label}</span>
            <span className={`${styles.value} tabular`}>{item.value}</span>
          </div>
        ))}
        {ctx?.newsExplanation ? (
          <p className={styles.label}>{ctx.newsExplanation}</p>
        ) : null}
      </div>
    </details>
  );
}
