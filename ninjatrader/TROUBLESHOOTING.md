# Troubleshooting the NinjaTrader bridge

## Dashboard stays OFFLINE

- Confirm only one pipe server is running. Stop `npm run mock:*` before using the AddOn.
- Confirm the AddOn window shows **running** after Start / Apply.
- Confirm pipe name remains `MBEdgeGuard.Live.v1`.
- Restart the dashboard (`npm run dev`) after the bridge is running.

## Instrument cannot be found

- Use the exact NinjaTrader instrument full name from the instrument picker.
- Rolled contracts change names (for example month codes). Update the bridge configuration after rolls.
- Documentation examples such as `MNQ 09-26` are placeholders, not guaranteed contracts.

## Account missing from the list

- Click Start after accounts have connected in NinjaTrader.
- Refresh by reopening the bridge window.
- Confirm the account appears under NinjaTrader’s Accounts tab.

## Prices missing (null)

- Level 1 data may arrive as separate bid/ask/last events. Wait for updates.
- Some providers omit session volume or P&L; EdgeGuard shows unavailable instead of inventing zeros.

## Compile errors in NinjaTrader

- Read the bottom error panel in the NinjaScript Editor.
- Ensure you pasted the full `MBEdgeGuardBridge.cs` contents.
- NinjaTrader uses .NET Framework 4.8 — do not introduce .NET 10-only syntax into the AddOn.

## “All pipe instances are busy”

- Another process still owns `MBEdgeGuard.Live.v1` (mock bridge or a previous AddOn instance).
- Stop mock scenarios, click Stop in the bridge window, restart NinjaTrader if needed.

## Safety

If you ever see order submission behavior, stop immediately and remove the AddOn. This Checkpoint 2 source is observational only and is covered by automated forbidden-method scans in the repository tests.
