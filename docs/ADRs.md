# Architecture Decision Records

## ADR 1 — Modular Monolith (Blazor WASM PWA + Single ASP.NET Core Host)

- **Context:** A household finance app used offline on phones by two parents, with lightweight cloud sync between devices.
- **Decision:** Keep a single .NET solution (`Geld.slnx`) with one shared domain library (`Geld.Domain`), one offline-first Blazor WebAssembly PWA (`Geld.App`), and one ASP.NET Core host (`Geld.Server`) deployed on Azure App Service Free (`F1`).
- **Consequences:** All business rules, validation, and balance/schedule math execute identically on client and server without duplicating logic or paying for multi-service orchestration.

## ADR 2 — Offline-First CAS Sync over Azure Blob Storage with 180-Day Blob Versioning

- **Context:** The server only stores small, independent JSON documents by key (`kindergeld.json` shared by the family, and `budget/{userId}.json` per member) with optimistic concurrency and undo history.
- **Decision:** Store each document in an Azure Blob Storage `documents` container accessed via `DefaultAzureCredential` (`allowSharedKeyAccess: false`), using HTTP ETag conditions (`IfNoneMatch: *` on insert, `IfMatch: <ETag>` on update) for compare-and-set concurrency and native **Blob Versioning** with a 180-day lifecycle expiry policy for point-in-time recovery. Local development falls back to `FileDocumentStore` in `.dev-data/`.
- **Consequences:** Zero cold starts, zero relational migration overhead, atomic ETag concurrency, and 6 months of immutable version history without maintaining SQL servers or schema migration scripts.

## ADR 3 — Deterministic Clock & Timers (`TimeProvider` + `BannedSymbols.txt`)

- **Context:** Kindergeld payment countdowns, due fixed costs, reserve carry-forward, and sync debounce/retry delays depend on dates and wall-clock intervals.
- **Decision:** Inject `TimeProvider` throughout domain logic, Blazor services, and server endpoints; enforce this at compile time via `BannedSymbols.txt` (`RS0030`) banning `DateTime.Now`, `DateTime.UtcNow`, `Task.Delay`, and legacy timers outside composition roots.
- **Consequences:** All date boundaries and sync timing paths test instantaneously and deterministically with `FakeTimeProvider` without `Thread.Sleep` flakiness.

## ADR 4 — Cost-Zero Hosting on Azure for Students

- **Context:** Hosted on an Azure for Students subscription alongside a separate sibling app (`kochbuch`), where Azure SQL `Basic` cost ~$5/month (~$60/year of student credit) and Azure SQL Free Offer forces a fixed 60-minute auto-pause delay (~55 wake-ups/month before lockout).
- **Decision:** Run Kassensturz on Azure App Service Linux `F1` ($0/mo) + `Standard_LRS` Blob Storage (~$0.001/mo) + Log Analytics / Application Insights capped at `0.15 GB/day` ($0/mo within the 5 GB/month free allowance) + Easy Auth Entra ID sign-in, defined declaratively in `infra/main.bicep`.
- **Consequences:** Eliminates the ~$5/month SQL database cost for Kassensturz with zero cold-start delay and no monthly auto-pause lockout risk, while keeping `Geld__StorageUri`, `Geld__Members`, and Easy Auth secrets out of source control.
