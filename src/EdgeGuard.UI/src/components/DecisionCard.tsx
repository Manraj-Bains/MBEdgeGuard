import type { DecisionState, Snapshot } from '../protocol/schema';
import styles from './DecisionCard.module.css';

interface DecisionCardProps {
  state: DecisionState;
  headline: string;
  explanation: string;
  whatToWaitFor: string[];
  blockers: string[];
  dataAgeMs?: number | null;
  guidanceEnabled: boolean;
}

const STATE_CLASS: Record<DecisionState, string> = {
  ready: styles.ready ?? '',
  wait: styles.wait ?? '',
  blocked: styles.blocked ?? '',
  offline: styles.offline ?? '',
  stale: styles.stale ?? '',
};

export function DecisionCard({
  state,
  headline,
  explanation,
  whatToWaitFor,
  blockers,
  dataAgeMs,
  guidanceEnabled,
}: DecisionCardProps) {
  return (
    <section
      className={`${styles.card} ${STATE_CLASS[state]}`}
      aria-live="polite"
      data-testid="decision-card"
      data-state={state}
    >
      <div className={styles.titleRow}>
        <div className={styles.stateLabel}>{state}</div>
      </div>
      <h1 className={styles.headline}>{headline}</h1>
      <p className={styles.explanation}>{explanation}</p>

      {whatToWaitFor.includes('Current bar is still forming.') && (
        <p className={styles.disabledNote}>Current bar is still forming.</p>
      )}

      {state === 'ready' && (
        <div className={styles.disclaimer} data-testid="ready-disclaimer">
          DEMO — NOT VALIDATED TRADING ADVICE
        </div>
      )}

      {state === 'stale' && dataAgeMs != null && (
        <p className={styles.disabledNote}>Exact data age: {dataAgeMs} ms</p>
      )}

      {guidanceEnabled && whatToWaitFor.length > 0 && (
        <>
          <div className={styles.sectionTitle}>What needs to happen</div>
          <ul className={styles.list}>
            {whatToWaitFor.map((item) => (
              <li key={item}>{item}</li>
            ))}
          </ul>
        </>
      )}

      {guidanceEnabled && blockers.length > 0 && (
        <>
          <div className={styles.sectionTitle}>Blockers</div>
          <ul className={styles.list}>
            {blockers.map((item) => (
              <li key={item}>{item}</li>
            ))}
          </ul>
        </>
      )}

      {!guidanceEnabled && state !== 'offline' && (
        <p className={styles.disabledNote}>Guidance is disabled until conditions clear.</p>
      )}
    </section>
  );
}

export function decisionFromSnapshot(
  snapshot: Snapshot | null,
  connectionState: string,
): Omit<DecisionCardProps, 'guidanceEnabled' | 'dataAgeMs'> {
  if (!snapshot || connectionState === 'offline') {
    return {
      state: 'offline',
      headline: 'BRIDGE OFFLINE',
      explanation: 'The local market-data bridge is not connected.',
      whatToWaitFor: [],
      blockers: [],
    };
  }

  return {
    state: snapshot.decision.state,
    headline: snapshot.decision.headline,
    explanation: snapshot.decision.explanation,
    whatToWaitFor: [
      ...snapshot.decision.whatToWaitFor,
      ...(snapshot.context?.series?.some((s) => s.currentFormingEndUtc)
        ? ['Current bar is still forming.']
        : []),
    ],
    blockers: snapshot.decision.blockers,
  };
}
