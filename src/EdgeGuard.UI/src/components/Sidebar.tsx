import styles from './Sidebar.module.css';
import type { Source } from '../protocol/schema';

export type NavId =
  | 'overview'
  | 'coach'
  | 'protection'
  | 'history'
  | 'research'
  | 'settings';

interface SidebarProps {
  active: NavId;
  onNavigate: (id: NavId) => void;
  connectionState: string;
  instrument: string;
  version: string;
  source: Source | null;
  collapsed?: boolean;
}

const NAV: { id: NavId; label: string }[] = [
  { id: 'overview', label: 'Overview' },
  { id: 'coach', label: 'Live Coach' },
  { id: 'protection', label: 'Account Protection' },
  { id: 'history', label: 'Session History' },
  { id: 'research', label: 'Research' },
  { id: 'settings', label: 'Settings' },
];

export function Sidebar({
  active,
  onNavigate,
  connectionState,
  instrument,
  version,
  source,
}: SidebarProps) {
  return (
    <aside className={styles.sidebar} aria-label="Main navigation">
      <div className={styles.brand}>
        <div className={styles.mark} aria-hidden>
          EG
        </div>
        <div className={styles.brandText}>
          <div className={styles.brandName}>MB EdgeGuard</div>
          <div className={styles.brandSub}>Decision support</div>
        </div>
      </div>

      <nav className={styles.nav}>
        {NAV.map((item) => (
          <button
            key={item.id}
            type="button"
            className={`${styles.navItem} ${active === item.id ? styles.navItemActive : ''}`}
            onClick={() => onNavigate(item.id)}
            aria-current={active === item.id ? 'page' : undefined}
          >
            {item.label}
          </button>
        ))}
      </nav>

      <div className={styles.footer}>
        <div className={styles.footerRow}>
          <span>Bridge</span>
          <span>{connectionState.toUpperCase()}</span>
        </div>
        <div className={styles.footerRow}>
          <span>Instrument</span>
          <span>{instrument}</span>
        </div>
        <div className={styles.footerRow}>
          <span className={styles.demoPill}>
            {source === 'ninjatrader' ? 'NT' : 'DEMO'}
          </span>
          <span>v{version}</span>
        </div>
      </div>
    </aside>
  );
}
