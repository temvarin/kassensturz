# Kassensturz

*Know what's left – of the Kindergeld and of the month.*

[![CI](https://github.com/temvarin/kassensturz/actions/workflows/ci.yml/badge.svg)](https://github.com/temvarin/kassensturz/actions/workflows/ci.yml)
[![License: PolyForm Noncommercial](https://img.shields.io/badge/license-PolyForm%20Noncommercial-informational)](LICENSE.md)

A household money app with two parts:
- **Kindergeld:** a pot for the children's Kindergeld that shows what came in, what was spent on what, and when the next payment arrives.
- **Budget:** a monthly budget that shows what is left of the salary after fixed costs and planned purchases.

It is an offline-capable web app (PWA) built with Blazor WebAssembly. The data lives on the phone; signed in, the family's phones sync through a small server on Azure.

**[Open the app →](https://kassensturz-temvarin-etcjhfhtguf4ard8.swedencentral-01.azurewebsites.net)** – and add it to your home screen to use it like an installed app ([how](#install-on-a-phone)).

| Kindergeld | Budget | Statistics | New spending |
|:---:|:---:|:---:|:---:|
| <img src="docs/screenshots/kindergeld.webp" width="200" alt="Kindergeld pot: 3,205.32 euros left, the next payment on 11 November in 27 days, a gold button to book 518 euros, and the latest entries"> | <img src="docs/screenshots/budget.webp" width="200" alt="Budget for October 2026: 1,358.13 euros freely available, a bar split into fixed costs and planned spendings, debited fixed costs struck through, the next one due in 5 days"> | <img src="docs/screenshots/statistik.webp" width="200" alt="Dark mode: Kindergeld spending this year by category as ranked bars, and money in and out per month"> | <img src="docs/screenshots/ausgabe.webp" width="200" alt="Dark mode: the sheet for a new spending, 34.90 euros for rain boots in the category Kleidung"> |

## Why

Kindergeld arrives every month on a date that depends on the last digit of the Kindergeldnummer, and it is meant for the children. Keeping it as its own pot answers two questions: how much of it is still there, and where did the rest go?

The salary has a different question: what can still be spent this month? Rent, subscriptions and insurance leave the account on fixed days, and some purchases are planned in advance. Subtract both and the rest is the real room to spend.

## Features

- **Kindergeld pot:**
  - The balance, with totals received and spent.
  - One tap books a month of Kindergeld for all children (259 € each). Other amounts, such as a starting balance or a back payment, can be entered by hand.
  - Spendings by category: suggested categories plus your own.
  - The next payment date and a countdown, from the official schedule for your Endziffer.
- **Statistics:** spending per category for the month, the year or all time, and money in and out per month.
- **Monthly budget:**
  - The net salary, minus fixed costs, minus purchases planned for the month, gives what is freely available. A fixed cost is debited every month on a day, or every few weeks from a first date: every 4 weeks is 13 times a year, so some months carry it twice.
  - Debited costs are struck through and the next one is marked.
  - Later months can be planned ahead.
  - A **Rücklage**, money besides the salary, covers months that cost more than the salary: such a month says "Gedeckt aus der Rücklage" instead of turning red, and later months start with what is left. Surpluses are not added, because the app can't know whether they were saved or spent.
- **Backups:** a backup file is saved through the phone's share sheet (Files, iCloud Drive, Google Drive) and can be loaded again on any device. A reminder appears when no backup was made in the last 30 days.
- **Sync between the family's phones:** signed in with Microsoft, both parents share one Kindergeld pot, and each budget stays private. Changes made offline go out with the next sync. Without signing in, nothing leaves the phone.
- **Works offline**, installs to the home screen on iPhone and Android, and follows the phone's dark mode. No tracking.

## Install on a phone

- **iPhone:** open the app in **Safari** → Share → *Add to Home Screen*.
- **Android:** open the app in **Chrome** → ⋮ menu → *Add to Home screen* → *Install*.

Use the installed app rather than a browser tab. Browsers treat installed apps' storage as more important, and on iPhone a tab and the installed app don't share data.

## Engineering highlights

- **All logic in a plain domain library.** `Geld.Domain` computes balances, statistics, payment dates and the month overview. Razor pages only display read-only views (`IReadOnlyKindergeldPot`, `IReadOnlyBudget`) and pass user input through one service per area so no change can appear without being stored and queued for sync.
- **Encapsulated state & versioned local storage.** State changes only through domain methods (`Receive`, `Spend`, `AddDeduction`, `Plan`), which enforce invariants on both client and server. `localStorage` data (`schema: 3`) and backup files (`schema: 2`) migrate forward from older versions and quarantine unreadable payloads aside unchanged so the user can export them. Sync requests carry a protocol number (`4`) so outdated clients reload cleanly.
- **Sync without lost updates.** Each phone diffs against the last confirmed server state item by item, sends whole updated items idempotently, rebases concurrent local edits, and remembers unconfirmed edits across lost network responses. Server clocks are authoritative; phone clocks are never trusted for conflict resolution.
- **Concurrency & 180-day recovery without a database server.** Each synced document (`kindergeld.json` and `budget/{userId}.json`) is stored in Azure Blob Storage with HTTP ETag compare-and-set (`IfNoneMatch: *` / `IfMatch: <ETag>`) and Azure Blob Versioning configured to expire prior versions after 180 days.
- **Zero-password security & CSP.** GitHub deploys through OIDC, the web app reaches Blob Storage through Managed Identity RBAC (`allowSharedKeyAccess: false`), Easy Auth handles Microsoft Entra sign-in for listed `Geld__Members`, and a strict Content Security Policy blocks inline scripts and framing while marking API responses `no-store`.
- **Tests with deterministic time.** An injected `TimeProvider` (enforced at compile time via `BannedSymbols.txt`, [ADR 3](docs/ADRs.md)) lets xUnit domain tests (including a 50-seed randomized 3-device sync convergence test), bUnit UI tests (against the real server in memory with fault injection), and file/memory/Azurite document store contract tests run deterministically with zero waits.

## Architecture

One .NET 10 solution: a Blazor WebAssembly app (`Geld.App`) and a small ASP.NET Core host (`Geld.Server`), both built on `Geld.Domain`. See [docs/ADRs.md](docs/ADRs.md) for the architectural decisions.

```
src/
  Geld.Domain/           Kindergeld/, Budgeting/, Sync/, SharedKernel/, Contracts/, Storage/
  Geld.App/              Blazor WebAssembly PWA: Kindergeld/, Budgeting/, Sync/, Backup/, Shell/
  Geld.Server/           ASP.NET Core host: Account/, Sync/, Hosting/
infra/                   Declarative Azure infrastructure (main.bicep, main.bicepparam)
tests/
  Geld.Domain.Tests/     Domain, 50-seed fuzz sync, schema migration & compatibility tests
  Geld.App.Tests/        bUnit UI and end-to-end sync retry tests
  Geld.Server.Tests/     API, security headers, Easy Auth, File/Memory/Azurite Blob store tests
docs/                    ADRs, architecture diagrams, screenshots
```

## Development

Requires the .NET 10 SDK and, for publishing, the WebAssembly build tools:

```bash
dotnet workload install wasm-tools
```

```bash
dotnet run --project src/Geld.App      # http://localhost:8081, standalone PWA
dotnet run --project src/Geld.Server   # http://localhost:8082, PWA + local file-backed /api (.dev-data/)
dotnet test Geld.slnx                  # domain, bUnit app, and server/store tests (set GELD_TEST_STORAGE for Azurite)
dotnet publish src/Geld.Server/Geld.Server.csproj -c Release -o publish
```

In Development (`Properties/launchSettings.json`), `Geld.Server` signs requests in as `dev` and stores synced JSON documents in `.dev-data/` with no external dependencies required.

### Restoring an earlier document version

All prior versions of `kindergeld.json` and `budget/{userId}.json` are kept for 180 days via Azure Blob Versioning in the `documents` container:

```bash
az storage blob list --account-name <storage-account> --auth-mode login -c documents --prefix kindergeld.json --include v -o table
az storage blob copy start --account-name <storage-account> --auth-mode login --destination-container documents --destination-blob kindergeld.json --source-uri "https://<storage-account>.blob.core.windows.net/documents/kindergeld.json?versionid=<version-id>"
```

### Updating yearly data

Update `Schedule` and `MonthlyPerChild` in [Familienkasse.cs](src/Geld.Domain/Kindergeld/Familienkasse.cs) from the [official table](https://www.arbeitsagentur.de/familie-und-kinder/auszahlungstermine), then run `dotnet test Geld.slnx`.

## Deployment

Azure infrastructure lives declaratively in [infra/main.bicep](infra/main.bicep) (Sweden Central):
- **App Service (`F1` Free Linux plan):** hosts `Geld.Server` + static PWA with Easy Auth (`Geld__Members` allowlist).
- **Storage Account (`Standard_LRS`, shared keys disabled):** `documents` container accessed via Managed Identity (`Storage Blob Data Contributor`), Blob Versioning enabled, and a 180-day non-current version lifecycle expiry rule.
- **Log Analytics + Application Insights:** free tier (capped at `0.15 GB/day`).

Running cost is **~$0.001/month** (essentially free on Azure for Students).

Every push to `main` runs [.github/workflows/ci.yml](.github/workflows/ci.yml):
1. **Test and publish:** validates `infra/main.bicep`, runs all Release tests (including `BlobDocumentStoreTests` against an Azurite container), and on `main` pushes installs `wasm-tools`, publishes `Geld.Server`, and uploads the `app` artifact.
2. **Deploy and check:** deploys to App Service via GitHub OIDC and verifies the live service worker version, `/budget`, and `401` on `/api/whoami`.

**Rolling back:** in GitHub Actions, open the last good run and select *Re-run jobs → Deploy and check*.

## Sources & License

- Kindergeld rate and payment dates: Bundesagentur für Arbeit / Familienkasse, [Auszahlungstermine](https://www.arbeitsagentur.de/familie-und-kinder/auszahlungstermine).
- Fonts: [Onest](https://github.com/googlefonts/onest) and [Unbounded](https://github.com/googlefonts/unbounded) (SIL Open Font License, `src/Geld.App/wwwroot/fonts/`).
- Icons: [Tabler Icons](https://tabler.io/icons) (MIT). See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
- Source-available under the [PolyForm Noncommercial License 1.0.0](LICENSE.md).
