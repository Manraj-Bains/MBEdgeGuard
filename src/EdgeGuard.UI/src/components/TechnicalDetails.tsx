import type { Snapshot } from '../protocol/schema';
import styles from './TechnicalDetails.module.css';

interface TechnicalDetailsProps {
  snapshot: Snapshot | null;
  connectionState: string;
  dataAgeMs: number | null;
  defaultOpen?: boolean;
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
}: TechnicalDetailsProps) {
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

  return (
    <details className={styles.section} open={defaultOpen}>
      <summary className={styles.summary}>Technical details</summary>
      <div className={styles.body}>
        {items.map((item) => (
          <div className={styles.item} key={item.label}>
            <span className={styles.label}>{item.label}</span>
            <span className={`${styles.value} tabular`}>{item.value}</span>
          </div>
        ))}
      </div>
    </details>
  );
}
