import type { AppSettings } from './schema';
import { DEFAULT_SETTINGS } from './schema';

const STORAGE_KEY = 'mbedgeguard.settings.v1';

export function loadSettings(): AppSettings {
  try {
    const raw = localStorage.getItem(STORAGE_KEY);
    if (!raw) {
      return { ...DEFAULT_SETTINGS };
    }
    const parsed = JSON.parse(raw) as Partial<AppSettings>;
    return {
      beginnerMode: parsed.beginnerMode ?? DEFAULT_SETTINGS.beginnerMode,
      staleThresholdMs:
        typeof parsed.staleThresholdMs === 'number'
          ? Math.min(60_000, Math.max(500, parsed.staleThresholdMs))
          : DEFAULT_SETTINGS.staleThresholdMs,
      selectedInstrument:
        parsed.selectedInstrument ?? DEFAULT_SETTINGS.selectedInstrument,
      confirmationInstrument:
        parsed.confirmationInstrument ?? DEFAULT_SETTINGS.confirmationInstrument,
      showTechnicalDetails:
        parsed.showTechnicalDetails ?? DEFAULT_SETTINGS.showTechnicalDetails,
      humanReviewedResearch:
        parsed.humanReviewedResearch ?? DEFAULT_SETTINGS.humanReviewedResearch,
      evidenceGuidanceEnabled:
        parsed.evidenceGuidanceEnabled ?? DEFAULT_SETTINGS.evidenceGuidanceEnabled,
      researchReportJson:
        parsed.researchReportJson ?? DEFAULT_SETTINGS.researchReportJson,
      newsCalendarCsv: parsed.newsCalendarCsv ?? DEFAULT_SETTINGS.newsCalendarCsv,
      riskProfileJson: parsed.riskProfileJson ?? DEFAULT_SETTINGS.riskProfileJson,
    };
  } catch {
    return { ...DEFAULT_SETTINGS };
  }
}

export function saveSettings(settings: AppSettings): void {
  localStorage.setItem(STORAGE_KEY, JSON.stringify(settings));
}
