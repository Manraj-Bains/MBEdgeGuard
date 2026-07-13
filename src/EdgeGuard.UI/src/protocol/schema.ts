import { z } from 'zod';

export const DecisionStateSchema = z.enum([
  'ready',
  'wait',
  'blocked',
  'offline',
  'stale',
]);

export const ConnectionStateSchema = z.enum(['live', 'offline', 'stale']);
export const SourceSchema = z.enum(['mock', 'ninjatrader']);

export const MarketContextSchema = z
  .object({
    analyticsVersion: z.string().optional(),
    strategyVersion: z.string().optional(),
    seriesHealth: z
      .object({
        m1: z.string().optional(),
        m5: z.string().optional(),
        m15: z.string().optional(),
        confM1: z.string().optional(),
        confM5: z.string().optional(),
      })
      .optional(),
    vwap: z.number().nullable().optional(),
    atr1: z.number().nullable().optional(),
    atr5: z.number().nullable().optional(),
    atr15: z.number().nullable().optional(),
    trendEfficiency: z.number().nullable().optional(),
    relativeVolume: z.number().nullable().optional(),
    vwapCrossings: z.number().int().nullable().optional(),
    newsStatus: z.string().optional(),
    newsExplanation: z.string().optional(),
    candidateObserved: z.boolean().optional(),
    validationStatus: z.string().optional(),
    guidanceActivated: z.boolean().optional(),
    confirmationInstrument: z.string().nullable().optional(),
    confirmationAgreement: z.string().optional(),
    confirmationUnavailableReason: z.string().optional(),
    contextReady: z.boolean().optional(),
    contextReadyReason: z.string().optional(),
    barsTimestampConvention: z.string().optional(),
    effectiveMarketTimeUtc: z.string().nullable().optional(),
    analyticsCalculatedAtUtc: z.string().nullable().optional(),
    vwapUnavailableReason: z.string().optional(),
    atr1UnavailableReason: z.string().optional(),
    atr5UnavailableReason: z.string().optional(),
    atr15UnavailableReason: z.string().optional(),
    trendEfficiencyUnavailableReason: z.string().optional(),
    relativeVolumeUnavailableReason: z.string().optional(),
    vwapCrossingsUnavailableReason: z.string().optional(),
    diagnosticsErrors: z.array(z.string()).optional(),
    series: z
      .array(
        z.object({
          seriesKey: z.string().optional(),
          instrumentFullName: z.string().optional(),
          intervalType: z.string().optional(),
          intervalValue: z.number().optional(),
          health: z.string().optional(),
          barsLoaded: z.number().optional(),
          minimumBarsRequired: z.number().optional(),
          analyticsReady: z.boolean().optional(),
          requestStartUtc: z.string().nullable().optional(),
          requestCompletedUtc: z.string().nullable().optional(),
          firstBarUtc: z.string().nullable().optional(),
          latestCompletedBarUtc: z.string().nullable().optional(),
          currentFormingStartUtc: z.string().nullable().optional(),
          currentFormingEndUtc: z.string().nullable().optional(),
          latestRealtimeUpdateUtc: z.string().nullable().optional(),
          effectiveMarketTimeUtc: z.string().nullable().optional(),
          barsTimestampConvention: z.string().optional(),
          callbackErrorCode: z.string().nullable().optional(),
          callbackErrorMessage: z.string().nullable().optional(),
          processingError: z.string().nullable().optional(),
          staleReason: z.string().nullable().optional(),
          gapWarning: z.string().nullable().optional(),
        }),
      )
      .optional(),
    liveDecisionState: z.string().optional(),
    technicalEvidence: z.array(z.string()).optional(),
    stopDistancePoints: z.number().nullable().optional(),
    pointValue: z.number().nullable().optional(),
  })
  .optional();

export const SnapshotSchema = z.object({
  schemaVersion: z.literal(1),
  type: z.literal('snapshot'),
  source: SourceSchema,
  sequence: z.number().int().nonnegative(),
  sentAtUtc: z.string().min(1),
  connection: z.object({
    state: ConnectionStateSchema,
    provider: z.string(),
  }),
  market: z.object({
    instrument: z.string(),
    tickSize: z.number().nullable().optional(),
    last: z.number().nullable(),
    bid: z.number().nullable(),
    ask: z.number().nullable(),
    lastTradeVolume: z.number().int().nullable().optional(),
    sessionVolume: z.number().int().nonnegative().nullable(),
    marketDataTimeUtc: z.string().nullable().optional(),
    direction: z.enum(['up', 'down', 'unclear']),
    activity: z.enum(['quiet', 'normal', 'very_active']),
    speed: z.enum(['slow', 'normal', 'fast']),
    condition: z.enum(['trending', 'ranging', 'unclear']),
  }),
  decision: z.object({
    state: DecisionStateSchema,
    headline: z.string(),
    explanation: z.string(),
    whatToWaitFor: z.array(z.string()),
    blockers: z.array(z.string()),
  }),
  risk: z.object({
    accountName: z.string().nullable(),
    accountProvider: z.string().nullable().optional(),
    accountStatus: z.string().nullable().optional(),
    position: z.enum(['flat', 'long', 'short']),
    quantity: z.number().int(),
    averagePrice: z.number().nullable().optional(),
    unrealizedPnl: z.number().nullable(),
    realizedPnl: z.number().nullable().optional(),
    workingOrderCount: z.number().int().nullable().optional(),
    latestExecution: z.string().nullable().optional(),
    bufferRemaining: z.number().nullable(),
    maximumPlannedRisk: z.number().nullable(),
    suggestedContracts: z.number().int().nullable(),
  }),
  context: MarketContextSchema,
  bridge: z
    .object({
      configured: z.boolean().optional(),
      running: z.boolean().optional(),
      dashboardConnected: z.boolean().optional(),
      instrumentSubscribed: z.boolean().optional(),
      accountSubscribed: z.boolean().optional(),
      lastError: z.string().nullable().optional(),
    })
    .optional(),
  sessionReview: z
    .object({
      tradesTaken: z.number().optional(),
      validSetupTrades: z.number().optional(),
      tradesOutsideEligibility: z.number().optional(),
      consecutiveLosses: z.number().optional(),
      decisionEvents: z.number().optional(),
      overtradingWarning: z.boolean().optional(),
      missingDataWarnings: z.number().optional(),
    })
    .optional(),
});

export type Snapshot = z.infer<typeof SnapshotSchema>;
export type DecisionState = z.infer<typeof DecisionStateSchema>;
export type Source = z.infer<typeof SourceSchema>;

export const HostEnvelopeSchema = z.object({
  kind: z.string(),
  payload: z.unknown().optional(),
  effectiveConnectionState: ConnectionStateSchema,
  dataAgeMs: z.number().nullable().optional(),
  receivedAtUtc: z.string().optional(),
  staleThresholdMs: z.number().optional(),
});

export type HostEnvelope = z.infer<typeof HostEnvelopeSchema>;

export interface SessionLogEntry {
  id: string;
  at: string;
  type: string;
  message: string;
}

export interface AppSettings {
  beginnerMode: boolean;
  staleThresholdMs: number;
  selectedInstrument: string;
  confirmationInstrument: string;
  showTechnicalDetails: boolean;
  humanReviewedResearch: boolean;
  evidenceGuidanceEnabled: boolean;
  researchReportJson: string;
  newsCalendarCsv: string;
  riskProfileJson: string;
}

export const DEFAULT_SETTINGS: AppSettings = {
  beginnerMode: true,
  staleThresholdMs: 2000,
  selectedInstrument: 'MNQ DEMO',
  confirmationInstrument: '',
  showTechnicalDetails: false,
  humanReviewedResearch: false,
  evidenceGuidanceEnabled: false,
  researchReportJson: '',
  newsCalendarCsv: '',
  riskProfileJson: '',
};
