import styles from './Header.module.css';
import type { Source } from '../protocol/schema';

interface HeaderProps {
  instrument: string;
  connectionState: string;
  dataAgeMs: number | null;
  source: Source | null;
  beginnerMode: boolean;
  onToggleMode: () => void;
  onOpenSettings: () => void;
}

function formatAge(ms: number | null): string {
  if (ms === null) {
    return '—';
  }
  if (ms < 1000) {
    return `${ms} ms`;
  }
  return `${(ms / 1000).toFixed(1)} s`;
}

export function Header({
  instrument,
  connectionState,
  dataAgeMs,
  source,
  beginnerMode,
  onToggleMode,
  onOpenSettings,
}: HeaderProps) {
  const stateClass =
    connectionState === 'live'
      ? styles.live
      : connectionState === 'stale'
        ? styles.stale
        : styles.offline;

  const sourceLabel =
    source === 'ninjatrader' ? 'NINJATRADER DATA' : 'DEMO DATA';
  const sourceClass =
    source === 'ninjatrader' ? styles.liveData : styles.demo;

  return (
    <header className={styles.header}>
      <div className={styles.left}>
        <div className={styles.instrument}>{instrument}</div>
        <span className={`${styles.badge} ${sourceClass}`} data-testid="source-badge">
          {sourceLabel}
        </span>
        <span className={`${styles.badge} ${stateClass}`}>
          <span className={styles.dot} aria-hidden />
          Bridge {connectionState.toUpperCase()}
        </span>
        <span className={styles.meta}>Data age {formatAge(dataAgeMs)}</span>
      </div>
      <div className={styles.right}>
        <button type="button" className={styles.toggle} onClick={onToggleMode}>
          {beginnerMode ? 'Beginner mode' : 'Advanced mode'}
        </button>
        <button type="button" className={styles.toggle} onClick={onOpenSettings}>
          Settings
        </button>
      </div>
    </header>
  );
}
