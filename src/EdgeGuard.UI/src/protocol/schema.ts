import { z } from 'zod';

export const DecisionStateSchema = z.enum([
  'ready',
  'wait',
  'blocked',
  'offline',
  'stale',
]);

export const ConnectionStateSchema = z.enum(['live', 'offline', 'stale']);

export const SnapshotSchema = z.object({
  schemaVersion: z.literal(1),
  type: z.literal('snapshot'),
  source: z.literal('mock'),
  sequence: z.number().int().nonnegative(),
  sentAtUtc: z.string().min(1),
  connection: z.object({
    state: ConnectionStateSchema,
    provider: z.string(),
  }),
  market: z.object({
    instrument: z.string(),
    last: z.number(),
    bid: z.number(),
    ask: z.number(),
    sessionVolume: z.number().int().nonnegative(),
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
    position: z.enum(['flat', 'long', 'short']),
    quantity: z.number().int(),
    unrealizedPnl: z.number().nullable(),
    bufferRemaining: z.number().nullable(),
    maximumPlannedRisk: z.number().nullable(),
    suggestedContracts: z.number().int().nullable(),
  }),
});

export type Snapshot = z.infer<typeof SnapshotSchema>;
export type DecisionState = z.infer<typeof DecisionStateSchema>;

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
