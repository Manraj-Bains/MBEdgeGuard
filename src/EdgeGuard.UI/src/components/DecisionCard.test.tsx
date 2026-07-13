import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { DecisionCard } from '../components/DecisionCard';
import { Header } from '../components/Header';
import { MarketCards } from '../components/MarketCards';
import { AccountCard } from '../components/AccountCard';

describe('DecisionCard rendering', () => {
  it('renders wait state', () => {
    render(
      <DecisionCard
        state="wait"
        headline="WAIT FOR A BETTER SETUP"
        explanation="The simulated market currently has no clear direction."
        whatToWaitFor={['Price must leave the current range']}
        blockers={[]}
        guidanceEnabled
      />,
    );
    expect(screen.getByTestId('decision-card')).toHaveAttribute('data-state', 'wait');
    expect(screen.getByText('WAIT FOR A BETTER SETUP')).toBeInTheDocument();
  });

  it('renders offline state', () => {
    render(
      <DecisionCard
        state="offline"
        headline="BRIDGE OFFLINE"
        explanation="The local market-data bridge is not connected."
        whatToWaitFor={[]}
        blockers={[]}
        guidanceEnabled={false}
      />,
    );
    expect(screen.getByTestId('decision-card')).toHaveAttribute(
      'data-state',
      'offline',
    );
    expect(
      screen.getByText('The local market-data bridge is not connected.'),
    ).toBeInTheDocument();
  });

  it('renders stale state with age', () => {
    render(
      <DecisionCard
        state="stale"
        headline="DATA IS STALE"
        explanation="Guidance disabled"
        whatToWaitFor={[]}
        blockers={[]}
        dataAgeMs={3500}
        guidanceEnabled={false}
      />,
    );
    expect(screen.getByTestId('decision-card')).toHaveAttribute('data-state', 'stale');
    expect(screen.getByText(/Exact data age: 3500 ms/)).toBeInTheDocument();
  });

  it('shows ready disclaimer', () => {
    render(
      <DecisionCard
        state="ready"
        headline="DEMO SETUP AVAILABLE"
        explanation="Demo only"
        whatToWaitFor={[]}
        blockers={[]}
        guidanceEnabled
      />,
    );
    expect(screen.getByTestId('ready-disclaimer')).toHaveTextContent(
      'DEMO — NOT VALIDATED TRADING ADVICE',
    );
  });

  it('shows NinjaTrader analysis-not-enabled state', () => {
    render(
      <DecisionCard
        state="wait"
        headline="LIVE DATA CONNECTED"
        explanation="Real NinjaTrader data is flowing. Trading analysis has not been enabled yet."
        whatToWaitFor={[
          'Market-analysis engine will be added and tested in a later checkpoint.',
        ]}
        blockers={[]}
        guidanceEnabled
      />,
    );
    expect(screen.getByTestId('decision-card')).toHaveAttribute('data-state', 'wait');
    expect(screen.getByText('LIVE DATA CONNECTED')).toBeInTheDocument();
    expect(
      screen.getByText(/Trading analysis has not been enabled yet/),
    ).toBeInTheDocument();
    expect(screen.queryByTestId('ready-disclaimer')).not.toBeInTheDocument();
  });
});

describe('Source badge and NT market cards', () => {
  it('shows NINJATRADER DATA badge', () => {
    render(
      <Header
        instrument="MNQ 09-26"
        connectionState="live"
        dataAgeMs={120}
        source="ninjatrader"
        beginnerMode
        onToggleMode={() => undefined}
        onOpenSettings={() => undefined}
      />,
    );
    expect(screen.getByTestId('source-badge')).toHaveTextContent('NINJATRADER DATA');
  });

  it('shows DEMO DATA badge for mock', () => {
    render(
      <Header
        instrument="MNQ DEMO"
        connectionState="live"
        dataAgeMs={120}
        source="mock"
        beginnerMode
        onToggleMode={() => undefined}
        onOpenSettings={() => undefined}
      />,
    );
    expect(screen.getByTestId('source-badge')).toHaveTextContent('DEMO DATA');
  });

  it('shows loading and failed states for NinjaTrader beginner cards', () => {
    const { rerender } = render(
      <MarketCards
        source="ninjatrader"
        beginnerMode
        context={{
          seriesHealth: { m1: 'loading', m5: 'loading', m15: 'loading' },
          contextReady: false,
        }}
        market={{
          instrument: 'MNQ 09-26',
          last: 1,
          bid: 1,
          ask: 1,
          sessionVolume: null,
          direction: 'unclear',
          activity: 'normal',
          speed: 'normal',
          condition: 'unclear',
        }}
      />,
    );
    expect(screen.getAllByText('Loading').length).toBeGreaterThanOrEqual(4);

    rerender(
      <MarketCards
        source="ninjatrader"
        beginnerMode
        context={{
          seriesHealth: { m1: 'missing', m5: 'missing', m15: 'missing' },
          contextReady: false,
          contextReadyReason: 'm1=Missing',
        }}
        market={{
          instrument: 'MNQ 09-26',
          last: 1,
          bid: 1,
          ask: 1,
          sessionVolume: null,
          direction: 'unclear',
          activity: 'normal',
          speed: 'normal',
          condition: 'unclear',
        }}
      />,
    );
    expect(screen.getAllByText(/Not available/).length).toBeGreaterThanOrEqual(1);
  });

  it('shows read-only banner for NinjaTrader account card', () => {
    render(
      <AccountCard
        source="ninjatrader"
        configured
        risk={{
          accountName: 'Sim101',
          position: 'flat',
          quantity: 0,
          unrealizedPnl: null,
          bufferRemaining: null,
          maximumPlannedRisk: null,
          suggestedContracts: null,
        }}
      />,
    );
    expect(screen.getByTestId('readonly-banner')).toHaveTextContent('READ-ONLY CONNECTION');
    expect(screen.queryByText('Suggested contracts')).not.toBeInTheDocument();
  });
});
