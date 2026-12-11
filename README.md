# Claims Management Platform

A centralised claims platform for a regional insurer (six markets, motor and property claims).
**Claimants** submit claims, track progress, answer information requests and upload documents.
**Claims officers** work a prioritised queue, pick up and assess claims, request information, settle or reject, and see their own and the team's workload plus outstanding liability.

Stack: .NET 10 (ASP.NET Core minimal APIs, EF Core + SQLite) and Angular 21 (Angular Material), in one repository.
Messaging is **Azure Service Bus** instead of the brief's Kafka (a deliberate, recorded deviation; see `docs/DECISIONS.md`, Assumption 13). Without Docker or Azure the app runs on an in-memory transport behind the same `IMessageTransport` interface.

## Overview

- **Modular monolith** with a transactional outbox: a state change and its events are saved in one transaction, then relayed to the transport and handled by idempotent consumers (async triage, notifications).
- **Rich domain, thin endpoints.** All business rules live in `Claims.Domain` (`Claim` state machine, `TriagePolicy`, `Money`). There is deliberately no CQRS handler layer.
- **Contract-first frontend.** The API generates `docs/openapi.json`; the Angular app generates its types from it.
- **Async triage visible in the UI.** A new claim shows "Assessing" until the triage event is handled; the SPA polls (3 s on claim detail, 15 s for notifications).

More detail: [Architecture](docs/ARCHITECTURE.md), [API](docs/API.md), [Decisions and assumptions](docs/DECISIONS.md), [Walkthrough talk track](docs/WALKTHROUGH.md), [AI collaboration journal](docs/AI-JOURNAL.md).

## Prerequisites

- .NET 10 SDK (`global.json` pins `10.0.404` with `rollForward: latestFeature`)
- Node.js 20.19 or later and npm
- Optional: Docker, only for the Service Bus emulator

## Run

Open two terminals (PowerShell or any shell) at the repository root.

Once per machine, set the JWT signing key (any string of 32 bytes or more). It is deliberately not in `appsettings.json`, and the API refuses to start without it:

```powershell
dotnet user-secrets set Jwt:SigningKey "$([guid]::NewGuid())$([guid]::NewGuid())" --project backend/src/Claims.Api
```

Instead of user-secrets you can set the environment variable `Jwt__SigningKey`. User-secrets are read in the Development (default) and ServiceBus environments.

Terminal 1, the API (http://localhost:5080):

```powershell
dotnet run --project backend/src/Claims.Api
```

Terminal 2, the Angular app (http://localhost:4200, proxies `/api` to port 5080):

```powershell
cd frontend
npm install
npx ng serve
```

Open http://localhost:4200 and pick a demo user. There are no passwords (demo-grade auth, Assumption 2).

| User | Role |
|---|---|
| `alice@claimant.demo` | Claimant |
| `bob@claimant.demo` | Claimant |
| `olivia@officer.demo` | Claims officer |
| `omar@officer.demo` | Claims officer |

On first start the API creates `backend/src/Claims.Api/App_Data/claims.db` (SQLite) and seeds the four users and 12 sample claims across all markets and statuses (including some over the 14-day SLA). Delete the `App_Data` folder to reset. The schema comes from `EnsureCreated` (no migrations, ADR 3), so a `claims.db` created by an earlier build must be deleted after a schema change (the final fix wave added `InformationRequests.CancelledAt`; the architect-review fixes added `Claims.ReserveSetByOfficer` and a unique index on `Claims.Reference`). If an old `claims.db` is kept, startup or the first save fails with a missing-column error. On every start the API also re-triages any open claim still `Unassessed` (ADR 11).

Useful URLs: API docs UI `http://localhost:5080/scalar/v1`, OpenAPI document `http://localhost:5080/openapi/v1.json`, health `http://localhost:5080/health`.

## Test

```powershell
dotnet test backend/Claims.slnx
cd frontend
npx ng test --watch=false
npx ng build
```

Backend tests (xUnit) cover the domain state machine, persistence and the outbox, every API route, the event pipeline, concurrency retries, the dependency rule (architecture test), the Service Bus mapper and options validation, and the OpenAPI document. All but one use the in-memory transport and a temporary SQLite file, need no Docker and supply their own test signing key. The exception is `ServiceBusDeadLetterTests`, which starts the Service Bus emulator with Testcontainers, using `servicebus-emulator/Config.json`. It checks that a message whose handler always fails is dead-lettered after 10 deliveries. It is skipped when no Docker engine is found. Set `CLAIMS_REQUIRE_DOCKER=1` (for example in CI) to make it run, and fail if Docker is missing. Building the API regenerates `docs/openapi.json`.

To regenerate the frontend types after an API change: `cd frontend; npm run gen:api`.

## Azure Service Bus (optional transport)

Default is the in-memory transport. To use Service Bus:

1. Start the emulator: `docker compose up -d`. It defines topic `claim-events` with subscriptions `triage` and `notifications` in `servicebus-emulator/Config.json`.
2. Run the API with the ServiceBus environment: `dotnet run --project backend/src/Claims.Api --environment ServiceBus`.

For a real Standard-tier namespace set `Messaging__ServiceBus__ConnectionString` (environment variable or user-secrets; never commit it) and create the same topic and subscriptions (both subscriptions need sessions enabled, and the topic needs duplicate detection). The API refuses to start if the connection string is empty or a subscription maps to an unknown handler.

Message mapping: `MessageId` = event id (duplicate detection), `SessionId` = claim id (per-claim ordering), `Subject` = event type (subscription filters).

## What is verified and what is not

**Verified**

- Backend suite: `dotnet test backend/Claims.slnx` gave 111 passed, 1 skipped (the Docker-only dead-letter test), 0 failed after the scoring-gap fixes (AI journal entry 26). Before that it gave 109 passed, 0 failed, three runs in a row in the working tree after the architect-review fixes (99 before them, from a fresh clone of the earlier final commit; 89 before the final review fix wave).
- Frontend suite: `npx ng test --watch=false` gave 48 passed in 15 files, and `npx ng build` succeeded within the 500 kB initial budget (317.22 kB initial; login and the shell are lazy-loaded) after the frontend polish (entry 25 in the AI journal). Before the polish it gave 32 passed in 11 files (re-run after the architect-review fixes, which did not change the API contract: `npm run gen:api` produced no diff. Earlier, from a fresh clone of the previous final commit after `npm ci`; building the API and running `npm run gen:api` there left the clone with no changes). The run steps above were followed from an earlier clean clone (before the final fix wave): the API started, seeded and answered `/health`, login and `/scalar/v1`, and `ng serve` served the app (on alternative ports because 5080 and 4200 were in use on the dev machine).
- API flows exercised over HTTP against the running API: login, submit, async triage, pickup, request information, respond, settle, reserve and liability movement, document upload rejection.
- Signing-key handling against the built API (Production environment, no user-secrets): without a key it refused to start with the `Jwt:SigningKey is missing` message; with `Jwt__SigningKey` set, it answered `/health` and issued a token at login.
- Browser smoke check of the running app: login, claimant list, detail and new-claim form, officer queue ordering, pickup, officer detail actions and the dashboard. This found and fixed three issues (money shown as USD instead of GBP, the notification badge overlapping the user name, raw status names on the dashboard).
- Browser pass after the frontend polish (`ng serve --port 4300` against the running API): login, My claims, claim detail, new-claim validation, the queue, officer detail, the settle confirm dialog (cancelled), the dashboard, the notifications menu and the 375 px drawer. It found that the officer action forms reloaded the page on submit (no form directive was attached), which is now fixed with a spec.

**Not verified**

- The **Service Bus path end to end.** It is compiled and unit-tested (mapper, serializer, options validation, handler filter), but there is no Docker or Azure namespace on the development machine. `servicebus-emulator/Config.json` was written from memory of the emulator schema and must be validated against the emulator documentation before the first run. Both subscriptions dead-letter expired messages (`DeadLetteringOnMessageExpiration: true`) rather than dropping them. Dead-lettering and session behaviour have not been observed. `ServiceBusDeadLetterTests` now covers dead-lettering against the emulator and would also validate `Config.json`, but it has only been run without Docker (skipped, and when forced it fails with `DockerUnavailableException`). It still has to pass on a machine with Docker.
- Reading the signing key from **user-secrets** (Development and ServiceBus environments). The environment-variable path was checked, but the user-secrets path was not, to avoid writing to the dev machine's secret store.
- A full browser click-through of every action: respond, upload and download of documents, settle and reject from the UI, and marking a notification read.
- The Scalar UI at `/scalar/v1` was not opened (the OpenAPI document it renders is tested).

## Known gaps

See "Future work" in [docs/WALKTHROUGH.md](docs/WALKTHROUGH.md) and "Known limitations" in [docs/DECISIONS.md](docs/DECISIONS.md).
