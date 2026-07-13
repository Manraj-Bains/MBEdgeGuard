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
        Preferences stay on this computer. They do not change trading decisions —
        the bridge provides those.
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
        <span className={styles.label}>Selected instrument</span>
        <input
          className={styles.control}
          type="text"
          value={settings.selectedInstrument}
          onChange={(e) =>
            onChange({ ...settings, selectedInstrument: e.target.value })
          }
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
