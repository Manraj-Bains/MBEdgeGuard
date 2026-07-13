import type { Snapshot } from '../protocol/schema';
import styles from './SessionLog.module.css';

interface SessionHistoryProps {
  snapshot: Snapshot | null;
  logEntries: { id: string; at: string; type: string; message: string }[];
}

export function SessionHistoryView({ snapshot, logEntries }: SessionHistoryProps) {
  const review = snapshot?.sessionReview;
  return (
    <section className={styles.panel} aria-label="Session history">
      <h2 className={styles.title}>Session history</h2>
      <p className={styles.empty}>
        Observed account events only. Intent is not inferred. A losing trade that followed the
        plan is a valid planned loss — not automatically a mistake.
      </p>

      <ul className={styles.list}>
        <li className={styles.item}>
          <span className={styles.message}>
            Trades taken: {review?.tradesTaken ?? 0} · Valid setup trades:{' '}
            {review?.validSetupTrades ?? 0} · Outside eligibility:{' '}
            {review?.tradesOutsideEligibility ?? 0}
          </span>
        </li>
        <li className={styles.item}>
          <span className={styles.message}>
            Consecutive losses: {review?.consecutiveLosses ?? 0}
            {review?.overtradingWarning ? ' · Overtrading warning' : ''}
          </span>
        </li>
      </ul>

      <h3 className={styles.title}>Meaningful changes</h3>
      {logEntries.length === 0 ? (
        <p className={styles.empty}>No meaningful events yet.</p>
      ) : (
        <ul className={styles.list}>
          {logEntries.map((entry) => (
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
