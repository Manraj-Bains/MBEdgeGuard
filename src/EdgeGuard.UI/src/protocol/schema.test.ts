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

export const validNinjaSnapshot = {
  schemaVersion: 1 as const,
  type: 'snapshot' as const,
  source: 'ninjatrader' as const,
  sequence: 200,
  sentAtUtc: '2026-07-12T21:00:00.000Z',
  connection: {
    state: 'live' as const,
    provider: 'Sim101',
  },
  market: {
    instrument: 'MNQ 09-26',
    tickSize: 0.25,
    last: 22450.5,
    bid: null,
    ask: 22450.75,
    lastTradeVolume: 2,
    sessionVolume: null,
    marketDataTimeUtc: '2026-07-12T21:00:00.000Z',
    direction: 'unclear' as const,
    activity: 'normal' as const,
    speed: 'normal' as const,
    condition: 'unclear' as const,
  },
  decision: {
    state: 'wait' as const,
    headline: 'LIVE DATA CONNECTED',
    explanation:
      'Real NinjaTrader data is flowing. Trading analysis has not been enabled yet.',
    whatToWaitFor: [
      'Market-analysis engine will be added and tested in a later checkpoint.',
    ],
    blockers: [] as string[],
  },
  risk: {
    accountName: 'Sim101',
    accountProvider: null,
    accountStatus: null,
    position: 'flat' as const,
    quantity: 0,
    averagePrice: null,
    unrealizedPnl: null,
    realizedPnl: null,
    workingOrderCount: 0,
    latestExecution: null,
    bufferRemaining: null,
    maximumPlannedRisk: null,
    suggestedContracts: null,
  },
  bridge: {
    configured: true,
    running: true,
    dashboardConnected: true,
    instrumentSubscribed: true,
    accountSubscribed: true,
    lastError: null,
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

  it('accepts source == ninjatrader schema', () => {
    const result = SnapshotSchema.safeParse(validNinjaSnapshot);
    expect(result.success).toBe(true);
  });

  it('accepts nullable bid/ask/last', () => {
    const result = SnapshotSchema.safeParse({
      ...validNinjaSnapshot,
      market: {
        ...validNinjaSnapshot.market,
        last: null,
        bid: null,
        ask: null,
      },
    });
    expect(result.success).toBe(true);
  });

  it('accepts flat position with quantity 0 and null average price', () => {
    const result = SnapshotSchema.safeParse(validNinjaSnapshot);
    expect(result.success).toBe(true);
    if (result.success) {
      expect(result.data.risk.position).toBe('flat');
      expect(result.data.risk.quantity).toBe(0);
      expect(result.data.risk.averagePrice).toBeNull();
    }
  });

  it('keeps schema version 1 compatibility for mock and ninjatrader', () => {
    expect(SnapshotSchema.safeParse(validSnapshot).success).toBe(true);
    expect(SnapshotSchema.safeParse(validNinjaSnapshot).success).toBe(true);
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
