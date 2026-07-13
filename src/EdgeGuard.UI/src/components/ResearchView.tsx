import type { AppSettings, Snapshot } from '../protocol/schema';
import { MetricValidationPanel } from './MetricValidationPanel';
import styles from './SettingsView.module.css';

interface ResearchViewProps {
  settings: AppSettings;
  onChange: (next: AppSettings) => void;
  sourceLabel: string;
  validationStatus?: string | null;
  snapshot?: Snapshot | null;
  appVersion?: string;
}

export function ResearchView({
  settings,
  onChange,
  sourceLabel,
  validationStatus,
  snapshot = null,
  appVersion = '0.3.0',
}: ResearchViewProps) {
  const canEnable =
    settings.humanReviewedResearch && settings.researchReportJson.trim().length > 0;

  const formingNote = snapshot?.context?.series?.some((s) => s.currentFormingEndUtc)
    ? 'Current bar is still forming — confirmed analytics use completed bars only.'
    : null;

  return (
    <section className={styles.panel} aria-label="Research">
      <h2 className={styles.title}>Research</h2>
      <p className={styles.sub}>
        Live trade guidance stays locked until a reviewed research report is imported and
        explicitly activated. Historical results do not guarantee future results. Profitability
        has not been established.
      </p>

      {formingNote ? <p className={styles.hint}>{formingNote}</p> : null}

      <div className={styles.row}>
        <div>
          <div className={styles.label}>Strategy version</div>
          <div className={styles.hint}>strategy-tcp-1.0.0</div>
        </div>
        <div className={styles.hint}>{sourceLabel}</div>
      </div>

      <div className={styles.row}>
        <div>
          <div className={styles.label}>Analytics version</div>
          <div className={styles.hint}>analytics-1.1.0</div>
        </div>
        <div className={styles.hint}>{validationStatus ?? 'no activation'}</div>
      </div>

      <div className={styles.row}>
        <div>
          <div className={styles.label}>Bar timestamp convention</div>
          <div className={styles.hint}>
            {snapshot?.context?.barsTimestampConvention ?? 'CloseTime'} (NT GetTime = bar end)
          </div>
        </div>
      </div>

      <label className={styles.row}>
        <div>
          <div className={styles.label}>Paste research report JSON</div>
          <div className={styles.hint}>
            Import only real Strategy Analyzer exports. Do not invent results.
          </div>
        </div>
      </label>
      <textarea
        className={styles.textarea}
        rows={8}
        value={settings.researchReportJson}
        onChange={(e) => onChange({ ...settings, researchReportJson: e.target.value })}
        placeholder='{"schemaVersion":1,"strategyVersion":"strategy-tcp-1.0.0",...}'
        aria-label="Research report JSON"
      />

      <label className={styles.row}>
        <div>
          <div className={styles.label}>I reviewed this research report</div>
          <div className={styles.hint}>Required human gate before activation.</div>
        </div>
        <input
          type="checkbox"
          checked={settings.humanReviewedResearch}
          onChange={(e) =>
            onChange({
              ...settings,
              humanReviewedResearch: e.target.checked,
              evidenceGuidanceEnabled: e.target.checked
                ? settings.evidenceGuidanceEnabled
                : false,
            })
          }
          aria-label="Human reviewed research report"
        />
      </label>

      <label className={styles.row}>
        <div>
          <div className={styles.label}>Enable evidence-gated guidance</div>
          <div className={styles.hint}>
            Confirm before enabling. Changing strategy parameters invalidates activation. Never
            auto-enables after import.
          </div>
        </div>
        <input
          type="checkbox"
          checked={settings.evidenceGuidanceEnabled}
          disabled={!canEnable}
          onChange={(e) => {
            if (
              e.target.checked &&
              !window.confirm(
                'Enable evidence-gated guidance? This does not place orders. Only unlocks SETUP ELIGIBLE when validation gates pass.',
              )
            ) {
              return;
            }
            onChange({ ...settings, evidenceGuidanceEnabled: e.target.checked });
          }}
          aria-label="Enable evidence-gated guidance"
        />
      </label>

      <p className={styles.hint}>
        Validate offline with <code>npm run research:validate -- path\to\report.json</code>.
        Mock setup-eligible states remain DEMO — NOT VALIDATED TRADING ADVICE.
      </p>

      <p className={styles.hint}>
        Strategy Analyzer steps: baseline → commissions/slippage → in-sample → untouched OOS →
        walk-forward → sensitivity → long/short and session/volatility splits → export → import →
        human review → explicit activation. See docs/FINAL_RESEARCH_STEPS.md.
      </p>

      <MetricValidationPanel snapshot={snapshot} appVersion={appVersion} />
    </section>
  );
}
