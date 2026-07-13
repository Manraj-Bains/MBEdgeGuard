# Release (local)

## Commands

```bash
npm run install:all
npm run typecheck
npm run test
npm run build
npm run complete:verify
npm run release:local
```

`npm run release:local` writes `release/local-<timestamp>/` containing:

- Production WPF host + UI assets (from Release build)
- NinjaTrader source files (copy only — does **not** install into NinjaTrader)
- Install order + version manifest + checksums where practical
- README / start instructions

## What it never does

- Install into NinjaTrader custom folders
- Include credentials, brokerage secrets, or personal account logs
- Claim profitability or that NT runtime verification passed

## Related scripts

| Script | Purpose |
| --- | --- |
| `npm run complete:verify` | typecheck + test + build |
| `npm run build` | UI + .NET Release build |
| `npm run nt:copy-all` | Copy all NT sources to clipboard for manual paste |
| `npm run bridge:copy` | Copy bridge file to clipboard |
| `npm run research:validate` | Validate a research report JSON |
| `npm run data:label` | Offline research labelling tool |

See also: MANUAL_NINJATRADER_VERIFICATION.md, METRIC_VALIDATION.md, FINAL_RESEARCH_STEPS.md.
