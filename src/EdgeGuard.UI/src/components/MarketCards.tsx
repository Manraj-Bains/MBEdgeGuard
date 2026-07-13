import type { Snapshot, Source } from '../protocol/schema';
import styles from './MarketCards.module.css';

interface MarketCardsProps {
  market: Snapshot['market'] | null;
  source: Source | null;
  beginnerMode: boolean;
}

const DIRECTION: Record<string, { beginner: string; advanced: string }> = {
  up: { beginner: 'Upward', advanced: 'Up' },
  down: { beginner: 'Downward', advanced: 'Down' },
  unclear: { beginner: 'Unclear', advanced: 'Unclear' },
};

const ACTIVITY: Record<string, { beginner: string; advanced: string }> = {
  quiet: { beginner: 'Quiet', advanced: 'Quiet' },
  normal: { beginner: 'Normal', advanced: 'Normal' },
  very_active: { beginner: 'Very active', advanced: 'Very active' },
};

const SPEED: Record<string, { beginner: string; advanced: string }> = {
  slow: { beginner: 'Slow', advanced: 'Slow' },
  normal: { beginner: 'Normal', advanced: 'Normal' },
  fast: { beginner: 'Fast', advanced: 'Fast' },
};

const CONDITION: Record<string, { beginner: string; advanced: string }> = {
  trending: { beginner: 'Trending', advanced: 'Trending' },
  ranging: { beginner: 'Ranging', advanced: 'Ranging' },
  unclear: { beginner: 'Unclear', advanced: 'Unclear' },
};

function label(
  map: Record<string, { beginner: string; advanced: string }>,
  key: string,
  beginnerMode: boolean,
): string {
  const entry = map[key];
  if (!entry) {
    return 'Not available';
  }
  return beginnerMode ? entry.beginner : entry.advanced;
}

export function MarketCards({ market, source, beginnerMode }: MarketCardsProps) {
  const notCalculated = source === 'ninjatrader';

  const cards = [
    {
      label: 'Direction',
      value: notCalculated
        ? 'Not calculated yet'
        : market
          ? label(DIRECTION, market.direction, beginnerMode)
          : '—',
      hint: 'Which way price appears to be leaning',
    },
    {
      label: 'Market activity',
      value: notCalculated
        ? 'Not calculated yet'
        : market
          ? label(ACTIVITY, market.activity, beginnerMode)
          : '—',
      hint: 'How busy the market feels',
    },
    {
      label: 'Market speed',
      value: notCalculated
        ? 'Not calculated yet'
        : market
          ? label(SPEED, market.speed, beginnerMode)
          : '—',
      hint: 'How quickly prices are changing',
    },
    {
      label: 'Market condition',
      value: notCalculated
        ? 'Not calculated yet'
        : market
          ? label(CONDITION, market.condition, beginnerMode)
          : '—',
      hint: 'Trending, ranging, or unclear',
    },
  ];

  return (
    <section className={styles.grid} aria-label="Market overview">
      {cards.map((card) => (
        <article key={card.label} className={styles.card}>
          <div className={styles.label}>{card.label}</div>
          <div className={styles.value}>{card.value}</div>
          {beginnerMode && <div className={styles.hint}>{card.hint}</div>}
        </article>
      ))}
    </section>
  );
}
