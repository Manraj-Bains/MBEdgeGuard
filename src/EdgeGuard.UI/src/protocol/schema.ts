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
  showTechnicalDetails: boolean;
}

export const DEFAULT_SETTINGS: AppSettings = {
  beginnerMode: true,
  staleThresholdMs: 2000,
  selectedInstrument: 'MNQ DEMO',
  showTechnicalDetails: false,
};
