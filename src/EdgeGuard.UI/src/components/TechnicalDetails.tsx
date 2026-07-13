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

function valueOrReason(
  value: number | null | undefined,
  reason: string | null | undefined,
): string {
  if (value !== null && value !== undefined) {
    return fmt(value);
  }
  return reason && reason.trim().length > 0 ? `Unavailable — ${reason}` : '—';
}

export function TechnicalDetails({
  snapshot,
  connectionState,
  dataAgeMs,
  defaultOpen = false,
  advanced = false,
}: TechnicalDetailsProps) {
  const ctx = snapshot?.context;
  const confirmationLabel = (() => {
    const agreement = ctx?.confirmationAgreement ?? '—';
    const instrument = ctx?.confirmationInstrument ?? '—';
    if ((agreement === 'unavailable' || agreement === '—') && ctx?.confirmationUnavailableReason) {
      return `${instrument} (unavailable — ${ctx.confirmationUnavailableReason})`;
    }
    return `${instrument} (${agreement})`;
  })();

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
      { label: 'Context ready', value: ctx?.contextReady ? 'yes' : 'no' },
      { label: 'Context ready reason', value: ctx?.contextReadyReason ?? '—' },
      { label: 'Bar VWAP', value: valueOrReason(ctx?.vwap ?? null, ctx?.vwapUnavailableReason) },
      { label: 'ATR 1m', value: valueOrReason(ctx?.atr1 ?? null, ctx?.atr1UnavailableReason) },
      { label: 'ATR 5m', value: valueOrReason(ctx?.atr5 ?? null, ctx?.atr5UnavailableReason) },
      { label: 'ATR 15m', value: valueOrReason(ctx?.atr15 ?? null, ctx?.atr15UnavailableReason) },
      {
        label: 'Trend efficiency',
        value: valueOrReason(ctx?.trendEfficiency ?? null, ctx?.trendEfficiencyUnavailableReason),
      },
      {
        label: 'Relative volume',
        value: valueOrReason(ctx?.relativeVolume ?? null, ctx?.relativeVolumeUnavailableReason),
      },
      {
        label: 'VWAP crossings',
        value:
          ctx?.vwapCrossings == null
            ? ctx?.vwapCrossingsUnavailableReason
              ? `Unavailable — ${ctx.vwapCrossingsUnavailableReason}`
              : '—'
            : String(ctx.vwapCrossings),
      },
      { label: 'News status', value: ctx?.newsStatus ?? '—' },
      {
        label: 'Series health 1/5/15',
        value: ctx?.seriesHealth
          ? `${ctx.seriesHealth.m1 ?? '—'}/${ctx.seriesHealth.m5 ?? '—'}/${ctx.seriesHealth.m15 ?? '—'}`
          : '—',
      },
      { label: 'Confirmation', value: confirmationLabel },
      { label: 'Validation', value: ctx?.validationStatus ?? '—' },
      { label: 'Analytics version', value: ctx?.analyticsVersion ?? '—' },
    );

    for (const series of ctx?.series ?? []) {
      items.push({
        label: `Series ${series.seriesKey ?? '?'}`,
        value: [
          series.instrumentFullName ?? '',
          `${series.intervalValue ?? '?'}${series.intervalType ?? ''}`,
          series.health ?? '',
          `bars ${series.barsLoaded ?? 0}/${series.minimumBarsRequired ?? '?'}`,
          series.latestCompletedBarUtc ? `completed ${series.latestCompletedBarUtc}` : '',
          series.currentFormingEndUtc
            ? `forming ${series.currentFormingStartUtc ?? '?'}→${series.currentFormingEndUtc}`
            : '',
          series.latestRealtimeUpdateUtc ? `rt ${series.latestRealtimeUpdateUtc}` : '',
          series.callbackErrorMessage ? `callback ${series.callbackErrorMessage}` : '',
          series.processingError ? `proc ${series.processingError}` : '',
        ]
          .filter(Boolean)
          .join(' · '),
      });
    }

    for (const err of ctx?.diagnosticsErrors ?? []) {
      items.push({ label: 'Diagnostics', value: err });
    }
  }

  return (
    <details className={styles.section} open={defaultOpen || advanced}>
      <summary className={styles.summary}>
        {advanced ? 'Advanced market evidence' : 'Technical details'}
      </summary>
      <div className={styles.body}>
        {items.map((item, index) => (
          <div className={styles.item} key={`${item.label}-${index}`}>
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
