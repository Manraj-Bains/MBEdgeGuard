import { describe, expect, it } from 'vitest';
import { SnapshotSchema } from '../protocol/schema';
import { acceptSequence } from '../protocol/sequence';

export const validSnapshot = {
  schemaVersion: 1 as const,
  type: 'snapshot' as const,
  source: 'mock' as const,
  sequence: 100,
  sentAtUtc: '2026-07-12T20:00:00.000Z',
  connection: {
    state: 'live' as const,
    provider: 'MB EdgeGuard Mock Bridge',
  },
  market: {
    instrument: 'MNQ DEMO',
    last: 22450.25,
    bid: 22450.0,
    ask: 22450.25,
    sessionVolume: 125430,
    direction: 'unclear' as const,
    activity: 'normal' as const,
    speed: 'normal' as const,
    condition: 'ranging' as const,
  },
  decision: {
    state: 'wait' as const,
    headline: 'WAIT FOR A BETTER SETUP',
    explanation: 'The simulated market currently has no clear direction.',
    whatToWaitFor: [
      'Price must leave the current range',
      'Market activity must improve',
    ],
    blockers: [] as string[],
  },
  risk: {
    accountName: null,
    position: 'flat' as const,
    quantity: 0,
    unrealizedPnl: null,
    bufferRemaining: null,
    maximumPlannedRisk: null,
    suggestedContracts: null,
  },
};

describe('SnapshotSchema', () => {
  it('accepts a valid snapshot', () => {
    const result = SnapshotSchema.safeParse(validSnapshot);
    expect(result.success).toBe(true);
  });

  it('accepts null account values', () => {
    const result = SnapshotSchema.safeParse(validSnapshot);
    expect(result.success).toBe(true);
    if (result.success) {
      expect(result.data.risk.accountName).toBeNull();
      expect(result.data.risk.unrealizedPnl).toBeNull();
      expect(result.data.risk.bufferRemaining).toBeNull();
      expect(result.data.risk.maximumPlannedRisk).toBeNull();
      expect(result.data.risk.suggestedContracts).toBeNull();
    }
  });

  it('rejects malformed snapshots', () => {
    const result = SnapshotSchema.safeParse({
      ...validSnapshot,
      market: { ...validSnapshot.market, last: 'nope' },
    });
    expect(result.success).toBe(false);
  });

  it('rejects missing required fields', () => {
    const { market: _market, ...rest } = validSnapshot;
    const result = SnapshotSchema.safeParse(rest);
    expect(result.success).toBe(false);
  });
});

describe('acceptSequence', () => {
  it('accepts the first sequence', () => {
    expect(acceptSequence(null, 1)).toEqual({ accepted: true });
  });

  it('rejects duplicates', () => {
    expect(acceptSequence(10, 10)).toEqual({
      accepted: false,
      reason: 'duplicate',
    });
  });

  it('rejects out-of-order sequences', () => {
    expect(acceptSequence(10, 9)).toEqual({
      accepted: false,
      reason: 'out_of_order',
    });
  });
});
