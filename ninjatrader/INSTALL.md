# Install MB EdgeGuard Bridge in NinjaTrader 8

This AddOn is **read-only**. It observes market and account data and publishes snapshots to the local named pipe `MBEdgeGuard.Live.v1`. It cannot place, cancel, modify, or flatten orders.

**Important:** This repository does not compile the AddOn. You must compile it inside NinjaTrader. Do not assume it compiled successfully until NinjaTrader reports a successful build.

## Prerequisites

- NinjaTrader 8 installed
- MB EdgeGuard Checkpoint 1 dashboard already working with the mock bridge
- Stop the mock bridge before starting the NinjaTrader bridge (only one pipe server at a time)

## Steps

1. **Stop the mock bridge**  
   If `npm run mock:wait` (or blocked/ready) is running, press Ctrl+C.

2. **Back up NinjaScript files**  
   Copy your NinjaTrader `bin\Custom` folder (or at least existing AddOns) to a safe backup location.

3. **Open NinjaTrader 8.**

4. **Open the NinjaScript Editor**  
   Control Center → **New** → **NinjaScript Editor**.

5. **Create a new AddOn named `MBEdgeGuardBridge`**  
   In the NinjaScript Editor: right-click **AddOns** → **New AddOn** (or equivalent) and name it `MBEdgeGuardBridge`.

6. **Replace the generated source**  
   Either:
   - From the MB EdgeGuard repo root run `npm run bridge:copy`, then paste into the editor, **or**
   - Open `ninjatrader/MBEdgeGuardBridge.cs` and copy its full contents into the AddOn file, replacing all generated code.

7. **Compile with F5**  
   Press **F5** (or the Compile button). Read compile errors from the bottom panel if present and fix them before continuing.

8. **Open the bridge window**  
   Control Center → **New** → **MB EdgeGuard Bridge**.

9. **Select an exact instrument contract and account**  
   - Instrument must be the exact NinjaTrader full name (example format only: `MNQ 09-26`).  
   - Prefer **Sim101** for first verification.  
   - Do not use a hard-coded contract from documentation without confirming it exists in your database.

10. **Start the bridge**  
    Click **Start / Apply**. Confirm status shows bridge running and instrument/account selected.

11. **Start the EdgeGuard dashboard**  
    From the repo root:

    ```bash
    npm run dev
    ```

12. **Verify the source badge**  
    The dashboard header should show **NINJATRADER DATA** (not DEMO DATA).

13. **Verify the price against NinjaTrader**  
    Compare last/bid/ask in EdgeGuard’s Live market data card with a NinjaTrader chart or SuperDOM for the same instrument.

14. **Test with Sim101 first**  
    Confirm positions/account fields behave as expected on the simulation account before using any funded/prop connection.

15. **Remove or disable the AddOn**  
    - Click **Stop** in the bridge window, or  
    - Remove/disable the AddOn from the NinjaScript Editor and recompile, or  
    - Restore your backed-up Custom folder if needed.

## Safety reminder

Real NinjaTrader data does **not** mean trading advice is validated. Profitability has not been established. The bridge cannot trade.
