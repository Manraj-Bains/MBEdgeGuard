import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { DecisionCard } from '../components/DecisionCard';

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
});
