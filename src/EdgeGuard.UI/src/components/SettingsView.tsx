import type { AppSettings } from '../protocol/schema';
import styles from './SettingsView.module.css';

interface SettingsViewProps {
  settings: AppSettings;
  onChange: (next: AppSettings) => void;
}

export function SettingsView({ settings, onChange }: SettingsViewProps) {
  return (
    <section className={styles.panel} aria-label="Settings">
      <h2 className={styles.title}>Settings</h2>
      <p className={styles.sub}>
        Preferences stay on this computer. Real order submission is never available from this
        dashboard. Evidence-gated guidance is managed on the Research page.
      </p>

      <div className={styles.row}>
        <div>
          <div className={styles.label}>Beginner mode</div>
          <div className={styles.hint}>Use plain-language market labels</div>
        </div>
        <input
          type="checkbox"
          checked={settings.beginnerMode}
          onChange={(e) =>
            onChange({ ...settings, beginnerMode: e.target.checked })
          }
          aria-label="Beginner mode"
        />
      </div>

      <label className={styles.field}>
        <span className={styles.label}>Stale-data threshold (ms)</span>
        <input
          className={styles.control}
          type="number"
          min={500}
          max={60000}
          step={100}
          value={settings.staleThresholdMs}
          onChange={(e) =>
            onChange({
              ...settings,
              staleThresholdMs: Number(e.target.value) || 2000,
            })
          }
        />
      </label>

      <label className={styles.field}>
        <span className={styles.label}>Primary instrument label</span>
        <input
          className={styles.control}
          type="text"
          value={settings.selectedInstrument}
          onChange={(e) =>
            onChange({ ...settings, selectedInstrument: e.target.value })
          }
        />
      </label>

      <label className={styles.field}>
        <span className={styles.label}>Confirmation instrument (exact NT full name)</span>
        <input
          className={styles.control}
          type="text"
          value={settings.confirmationInstrument}
          onChange={(e) =>
            onChange({ ...settings, confirmationInstrument: e.target.value })
          }
          placeholder="Leave blank if unused"
        />
      </label>

      <label className={styles.field}>
        <span className={styles.label}>News calendar CSV import</span>
        <textarea
          className={styles.textarea}
          rows={5}
          value={settings.newsCalendarCsv}
          onChange={(e) => onChange({ ...settings, newsCalendarCsv: e.target.value })}
          placeholder="timestamp_utc,title,impact,currency,source,source_url,notes"
          aria-label="News calendar CSV"
        />
      </label>

      <label className={styles.field}>
        <span className={styles.label}>Risk profile JSON</span>
        <textarea
          className={styles.textarea}
          rows={5}
          value={settings.riskProfileJson}
          onChange={(e) => onChange({ ...settings, riskProfileJson: e.target.value })}
          placeholder="Paste config/risk-profile.example.json contents"
          aria-label="Risk profile JSON"
        />
      </label>

      <div className={styles.row}>
        <div>
          <div className={styles.label}>Expand technical details by default</div>
        </div>
        <input
          type="checkbox"
          checked={settings.showTechnicalDetails}
          onChange={(e) =>
            onChange({ ...settings, showTechnicalDetails: e.target.checked })
          }
          aria-label="Show technical details"
        />
      </div>
    </section>
  );
}
