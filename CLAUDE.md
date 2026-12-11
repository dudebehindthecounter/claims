# CLAUDE.md

Guidance for AI agents working in this repository: a time-boxed dev challenge, the Claims Management Platform. The panel grades the code **and** the documents, so the docs must stay true to the code.

## What this is

- **Backend:** .NET 10, ASP.NET Core minimal APIs, EF Core + SQLite (`backend/`). Projects: `Claims.Domain` (no dependencies), `Claims.Api` (feature folders plus `Infrastructure/`) and `Claims.Tests` (xUnit).
- **Frontend:** Angular 21 with Angular Material (`frontend/`), standalone components, signals, OnPush and zoneless change detection.
- **Messaging:** a transactional outbox, then `IMessageTransport` (in-memory by default, or Azure Service Bus), then `EventDispatcher`, then idempotent `IEventHandler`s (triage, notifications). Service Bus replaces the brief's Kafka on purpose: DECISIONS Assumption 13 and ADR 7, with the Kafka mapping in ARCHITECTURE section 6.

## Commands (run from the repository root)

```powershell
dotnet user-secrets set Jwt:SigningKey "<32+ chars>" --project backend/src/Claims.Api   # once per machine, required to run the API
dotnet run --project backend/src/Claims.Api                                              # API on :5080
dotnet test backend/Claims.slnx                                                          # backend tests
cd frontend; npx ng serve                                                                # SPA on :4200, proxies /api
cd frontend; npx ng test --watch=false; npx ng build                                     # frontend tests and build (500 kB initial budget)
cd frontend; npm run gen:api                                                             # regenerate types after an API change
```

- If a running API locks `Claims.Api/bin`, run tests with `--artifacts-path <scratch folder>`.
- Building the API regenerates `docs/openapi.json` (the build starts the host via `GetDocument.Insider`; `BuildContext.IsOpenApiGeneration` skips hosted services, seeding and the signing-key start check). After a contract change, commit `docs/openapi.json` and `frontend/src/app/core/api/schema.d.ts` together.
- `ServiceBusDeadLetterTests` needs Docker (Testcontainers). It is skipped without Docker. Set `CLAIMS_REQUIRE_DOCKER=1` to force it.
- After a schema change, delete `backend/src/Claims.Api/App_Data` (`EnsureCreated`, no migrations, ADR 3).

## Rules that are easy to break

- **Business rules live in `Claims.Domain`** (`Claim` state machine, `Money`, `TriagePolicy`). Endpoints only load, check ownership, make one domain call, save and map. There is no CQRS handler layer (ADR 12). `DependencyRuleTests` enforces that the domain references nothing.
- **Money** is stored in minor units (`*Minor` long columns, because SQLite cannot SUM decimals) and is GBP everywhere (Assumption 1). The UI formats en-GB `£`. Never `$`.
- **Ownership:** a claimant asking for another claimant's resource gets **404, never 403**. Claimants never see the reserve (ADR 14). Reads take an explicit `internalView`/`includeReserve` flag with no default.
- **Time** comes from the injected `TimeProvider`, never `DateTime.UtcNow`, in production code. Background loops wait on real time. Tests use `FakeTimeProvider`.
- **Events:** domain events become outbox and timeline rows in the same `SaveChanges`. Handlers mutate the `DbContext` but never save: the dispatcher saves the side effect and the `ProcessedMessage` marker together. Payloads are serialized only with `EventJson.Options`. Notifiable events carry what `NotificationHandler` needs, and it must not read the `Claims` table.
- **Concurrency:** `Claim.Version` is the token. Commands go through `ClaimCommand.ExecuteAsync` (one retry on conflict, with the timestamp read inside the lambda).
- **Secrets:** nothing secret goes in `appsettings*.json`. The JWT key and a real Service Bus connection string come from user-secrets or environment variables. `Committed_appsettings_carry_no_signing_key` guards this.
- **Frontend:** Angular Material only, no new UI libraries. Use the tokens in `styles.scss` (`--app-*`), not hex values. Reactive forms need `[formGroup]` on the `<form>`. WCAG AA, and layouts must work down to 375 px.

## How work is done here

- **Test first**, and record the evidence: a failing test counts only if it ran and failed for the expected reason. A compile error is "compile-fail only". Read the real test output before claiming anything passes.
- **Verify before "done":** run the suites. For UI changes, also look at the rendered app; unit tests have missed real bugs here (USD formatting, forms that reloaded the page).
- **Keep the docs true.** When behaviour changes, update `README.md` (including "What is verified and what is not"), `docs/ARCHITECTURE.md`, `docs/API.md`, `docs/DECISIONS.md` and `docs/WALKTHROUGH.md` as relevant. A claim the code does not back is worse than a stated gap. Anything not run is listed as not verified.
- **Journal every significant step** in `docs/AI-JOURNAL.md` as a new numbered entry before the Process section. Use the headings Prompt, Accepted, Challenged or overridden, Reasoning, Evidence, plus a **My note** line in the human's voice where the human made the decision. Update the Process section's test counts.
- **Known limitations and deferred findings** go in DECISIONS "Known limitations", not silently dropped.
- Commits use Conventional Commits (`feat(web):`, `fix:`, `docs:`, `test:`). Do not commit `.claude/settings.local.json`, `.env` or `App_Data/`.
