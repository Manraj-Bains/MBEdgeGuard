import type { SessionLogEntry } from '../protocol/schema';
import styles from './SessionLog.module.css';

interface SessionLogProps {
  entries: SessionLogEntry[];
}

export function SessionLog({ entries }: SessionLogProps) {
  return (
    <section className={styles.panel} aria-label="Session log">
      <h2 className={styles.title}>Session log</h2>
      {entries.length === 0 ? (
        <p className={styles.empty}>No meaningful events yet.</p>
      ) : (
        <ul className={styles.list}>
          {entries.map((entry) => (
            <li key={entry.id} className={styles.item}>
              <span className={styles.time}>
                {new Date(entry.at).toLocaleTimeString([], {
                  hour: '2-digit',
                  minute: '2-digit',
                  second: '2-digit',
                })}
              </span>
              <span className={styles.message}>
                <strong>{entry.type}</strong> — {entry.message}
              </span>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}
