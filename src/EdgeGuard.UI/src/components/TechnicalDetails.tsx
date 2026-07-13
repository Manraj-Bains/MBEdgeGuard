import type { Snapshot } from '../protocol/schema';
import styles from './TechnicalDetails.module.css';

interface TechnicalDetailsProps {
  snapshot: Snapshot | null;
  connectionState: string;
  dataAgeMs: number | null;
  defaultOpen?: boolean;
}

export function TechnicalDetails({
  snapshot,
  connectionState,
  dataAgeMs,
  defaultOpen = false,
}: TechnicalDetailsProps) {
  const items: { label: string; value: string }[] = [
    { label: 'Last', value: snapshot ? snapshot.market.last.toFixed(2) : '—' },
    { label: 'Bid', value: snapshot ? snapshot.market.bid.toFixed(2) : '—' },
    { label: 'Ask', value: snapshot ? snapshot.market.ask.toFixed(2) : '—' },
    {
      label: 'Session volume',
      value: snapshot ? snapshot.market.sessionVolume.toLocaleString() : '—',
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
