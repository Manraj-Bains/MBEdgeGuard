import type { Snapshot, Source } from '../protocol/schema';
import styles from './MarketCards.module.css';

interface MarketCardsProps {
  market: Snapshot['market'] | null;
  source: Source | null;
  beginnerMode: boolean;
  context?: Snapshot['context'];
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

function seriesState(context: Snapshot['context'] | undefined): 'loading' | 'ready' | 'failed' | 'unknown' {
  const h = context?.seriesHealth;
  if (!h) return 'unknown';
  const primary = [h.m1, h.m5, h.m15];
  if (primary.some((s) => (s ?? '').toLowerCase() === 'loading')) return 'loading';
  if (context?.contextReady) return 'ready';
  if (primary.every((s) => (s ?? '').toLowerCase() === 'healthy')) return 'ready';
  if (primary.some((s) => ['missing', 'error'].includes((s ?? '').toLowerCase()))) return 'failed';
  return 'unknown';
}

export function MarketCards({ market, source, beginnerMode, context }: MarketCardsProps) {
  const state = source === 'ninjatrader' ? seriesState(context) : 'ready';

  const directionValue =
    state === 'loading'
      ? 'Loading'
      : state === 'failed'
        ? `Not available${context?.contextReadyReason ? ` — ${context.contextReadyReason}` : ''}`
        : market
          ? label(DIRECTION, market.direction, beginnerMode)
          : '—';

  const activityValue =
    state === 'loading'
      ? 'Loading'
      : context?.relativeVolumeUnavailableReason && state === 'ready'
        ? 'Insufficient history'
        : state === 'failed'
          ? 'Not available'
          : market
            ? label(ACTIVITY, market.activity, beginnerMode)
            : '—';

  const speedValue =
    state === 'loading'
      ? 'Loading'
      : state === 'failed'
        ? 'Not available'
        : market
          ? label(SPEED, market.speed, beginnerMode)
          : '—';

  const conditionValue =
    state === 'loading'
      ? 'Loading'
      : state === 'failed'
        ? 'Not available'
        : market
          ? label(CONDITION, market.condition, beginnerMode)
          : '—';

  const cards = [
    {
      label: 'Direction',
      value: directionValue,
      hint: 'Which way price appears to be leaning',
    },
    {
      label: 'Market activity',
      value: activityValue,
      hint: 'How busy the market feels',
    },
    {
      label: 'Market speed',
      value: speedValue,
      hint: 'How quickly prices are changing',
    },
    {
      label: 'Market condition',
      value: conditionValue,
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
