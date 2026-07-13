import type { Snapshot, Source } from '../protocol/schema';
import styles from './AccountCard.module.css';

interface AccountCardProps {
  risk: Snapshot['risk'] | null;
  source: Source | null;
  configured?: boolean;
}

function moneyOrNa(value: number | null | undefined): { text: string; na: boolean } {
  if (value === null || value === undefined) {
    return { text: 'Unavailable from provider', na: true };
  }
  return {
    text: value.toLocaleString(undefined, { style: 'currency', currency: 'USD' }),
    na: false,
  };
}

export function AccountCard({ risk, source, configured }: AccountCardProps) {
  const notConfigured = source === 'ninjatrader' && configured === false;

  const accountName = notConfigured
    ? 'Not configured'
    : risk?.accountName ?? 'Unavailable from provider';

  const rows: { label: string; value: string; na?: boolean }[] = [
    {
      label: 'Account name',
      value: accountName,
      na: !risk?.accountName || notConfigured,
    },
    {
      label: 'Account provider',
      value: risk?.accountProvider ?? 'Unavailable from provider',
      na: !risk?.accountProvider,
    },
    {
      label: 'Account status',
      value: risk?.accountStatus ?? 'Unavailable from provider',
      na: !risk?.accountStatus,
    },
    {
      label: 'Position',
      value: risk ? risk.position : 'Unavailable from provider',
      na: !risk,
    },
    {
      label: 'Quantity',
      // Real flat quantity may be 0; missing risk object is unavailable.
      value: risk ? String(risk.quantity) : 'Unavailable from provider',
      na: !risk,
    },
    {
      label: 'Average price',
      ...(() => {
        if (!risk || risk.averagePrice === null || risk.averagePrice === undefined) {
          return { value: 'Unavailable from provider', na: true };
        }
        return { value: risk.averagePrice.toFixed(2), na: false };
      })(),
    },
    {
      label: 'Unrealized P&L',
      ...(() => {
        const m = moneyOrNa(risk?.unrealizedPnl ?? null);
        return { value: m.text, na: m.na };
      })(),
    },
    {
      label: 'Realized P&L',
      ...(() => {
        const m = moneyOrNa(risk?.realizedPnl ?? null);
        return { value: m.text, na: m.na };
      })(),
    },
    {
      label: 'Working orders (selected instrument)',
      value:
        risk?.workingOrderCount === null || risk?.workingOrderCount === undefined
          ? 'Unavailable from provider'
          : String(risk.workingOrderCount),
      na: risk?.workingOrderCount === null || risk?.workingOrderCount === undefined,
    },
    {
      label: 'Latest execution',
      value: risk?.latestExecution ?? 'Unavailable from provider',
      na: !risk?.latestExecution,
    },
  ];

  // Checkpoint 1 mock coaching fields remain visible only for mock source.
  if (source !== 'ninjatrader') {
    rows.push(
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
            ? 'Unavailable from provider'
            : String(risk.suggestedContracts),
        na: risk?.suggestedContracts === null || risk?.suggestedContracts === undefined,
      },
    );
  }

  return (
    <section className={styles.card} aria-label="Account protection">
      <h2 className={styles.title}>Account protection</h2>
      {source === 'ninjatrader' && (
        <p className={styles.readonly} data-testid="readonly-banner">
          <strong>READ-ONLY CONNECTION</strong>
          <br />
          MB EdgeGuard cannot place or modify orders.
        </p>
      )}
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
