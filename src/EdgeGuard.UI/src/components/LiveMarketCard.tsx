import type { Snapshot } from '../protocol/schema';
import styles from './AccountCard.module.css';

interface LiveMarketCardProps {
  market: Snapshot['market'] | null;
}

function numOrNa(value: number | null | undefined, digits = 2): string {
  if (value === null || value === undefined) {
    return 'Unavailable from provider';
  }
  return value.toFixed(digits);
}

export function LiveMarketCard({ market }: LiveMarketCardProps) {
  const rows = [
    { label: 'Last', value: numOrNa(market?.last ?? null) },
    { label: 'Bid', value: numOrNa(market?.bid ?? null) },
    { label: 'Ask', value: numOrNa(market?.ask ?? null) },
    {
      label: 'Tick size',
      value: numOrNa(market?.tickSize ?? null, 4),
    },
    {
      label: 'Last market-data timestamp',
      value: market?.marketDataTimeUtc ?? 'Unavailable from provider',
    },
    {
      label: 'Session / daily volume',
      value:
        market?.sessionVolume === null || market?.sessionVolume === undefined
          ? 'Unavailable from provider'
          : market.sessionVolume.toLocaleString(),
    },
  ];

  return (
    <section className={styles.card} aria-label="Live market data" data-testid="live-market-card">
      <h2 className={styles.title}>Live market data</h2>
      <div className={styles.rows}>
        {rows.map((row) => (
          <div className={styles.row} key={row.label}>
            <span className={styles.label}>{row.label}</span>
            <span className={`${styles.value} tabular`}>{row.value}</span>
          </div>
        ))}
      </div>
    </section>
  );
}
