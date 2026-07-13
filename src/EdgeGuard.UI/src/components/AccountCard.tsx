import type { Snapshot } from '../protocol/schema';
import styles from './AccountCard.module.css';

interface AccountCardProps {
  risk: Snapshot['risk'] | null;
}

function moneyOrNa(value: number | null | undefined): { text: string; na: boolean } {
  if (value === null || value === undefined) {
    return { text: 'Not available from connection', na: true };
  }
  return { text: value.toLocaleString(undefined, { style: 'currency', currency: 'USD' }), na: false };
}

export function AccountCard({ risk }: AccountCardProps) {
  const rows: { label: string; value: string; na?: boolean }[] = [
    {
      label: 'Account name',
      value: risk?.accountName ?? 'Not available from connection',
      na: !risk?.accountName,
    },
    {
      label: 'Position',
      value: risk?.position ?? 'Not available from connection',
      na: !risk,
    },
    {
      label: 'Quantity',
      value: risk ? String(risk.quantity) : 'Not available from connection',
      na: !risk,
    },
    {
      label: 'Unrealized P&L',
      ...(() => {
        const m = moneyOrNa(risk?.unrealizedPnl ?? null);
        return { value: m.text, na: m.na };
      })(),
    },
    {
      label: 'Buffer remaining',
      ...(() => {
        const m = moneyOrNa(risk?.bufferRemaining ?? null);
        return { value: m.text, na: m.na };
      })(),
    },
    {
      label: 'Maximum planned risk',
      ...(() => {
        const m = moneyOrNa(risk?.maximumPlannedRisk ?? null);
        return { value: m.text, na: m.na };
      })(),
    },
    {
      label: 'Suggested contracts',
      value:
        risk?.suggestedContracts === null || risk?.suggestedContracts === undefined
          ? 'Not available from connection'
          : String(risk.suggestedContracts),
      na: risk?.suggestedContracts === null || risk?.suggestedContracts === undefined,
    },
  ];

  return (
    <section className={styles.card} aria-label="Account protection">
      <h2 className={styles.title}>Account protection</h2>
      <div className={styles.rows}>
        {rows.map((row) => (
          <div className={styles.row} key={row.label}>
            <span className={styles.label}>{row.label}</span>
            <span className={`${styles.value} ${row.na ? styles.na : ''} tabular`}>
              {row.value}
            </span>
          </div>
        ))}
      </div>
    </section>
  );
}
