# AI Journal

Each entry records the prompt, what was accepted, what was challenged or overridden, and why.

## 1. Planning session: read the challenge docs and write a plan

- **Prompt:** Attached the challenge documents (Dev Challenge.docx, Brief.docx) and asked: "/superpowers:writing-plans after go thru everything in the attached docs."
- **Accepted:** The AI produced a 15-task plan: a modular monolith, a transactional outbox, SQLite, money in minor units, demo-grade JWT auth and Angular role areas. The AI noted Docker is absent on the dev machine and added an InMemory transport fallback so every automated test runs without a broker.
- **Challenged or overridden:** Nothing at this point.
- **Reasoning:** A modular monolith with an outbox fits the 2-3 h time box while still showing reliable event publication. Minor-unit money avoids EF Core SQLite's inability to SUM decimals.

## 2. Azure Service Bus instead of Kafka (human override of the brief)

- **Prompt:** "use azure service bus instead of kafka"
- **Accepted:** The AI switched the messaging design to Azure Service Bus (topic `claim-events`, subscriptions `triage` and `notifications`).
- **Challenged or overridden:** This overrides the brief, which names Kafka. The AI flagged the deviation explicitly and recorded it as Assumption 13 in `docs/DECISIONS.md`.
- **Reasoning:** Service Bus gives sessions (per-claim ordering), per-consumer subscriptions, built-in dead-lettering and duplicate detection, which Kafka would need built. The trade-off is no log replay. Kafka remains swappable behind `IMessageTransport`.

## 3. In-house CQRS slice playbook (partially adopted)

- **Prompt:** Asked whether to incorporate an in-house CQRS slice playbook skill into the build.
- **Accepted:** Two of its principles: the business-vs-persistence boundary test and the evidence rules (a failing test only counts if it ran and failed for the expected reason; read real test output before claiming done).
- **Challenged or overridden:** The AI recommended against adopting the playbook wholesale, and the human agreed. Its command/handler layering and its legacy "responsibility calibration" procedure were rejected.
- **Reasoning:** The playbook is a legacy-refactoring procedure; this is a greenfield build with no legacy code to calibrate. The CQRS ceremony costs too much for the time box.

## 4. Clean Architecture, lite

- **Prompt:** Asked about incorporating Clean Architecture.
- **Accepted:** Its dependency rule, enforced by a test, and an `Infrastructure/` folder inside `Claims.Api`. The human chose this "lite" option on the AI's recommendation.
- **Challenged or overridden:** Rejected the full four-project layout (Domain, Application, Infrastructure, Api) and the repository and unit-of-work ports.
- **Reasoning:** The extra projects would add roughly 15-25 files to a 2-3 h box; they would reintroduce the command/handler layer from entry 3; repositories over EF's `DbContext` only pass calls through; and reporting queries would have to bypass them or be bent to fit. Split trigger: a second host process that needs the same use cases.

## 5. Execution mode

- **Prompt:** Chose subagent-driven execution (a fresh implementer and a reviewer per task).
- **Accepted:** Yes, as proposed.
- **Challenged or overridden:** Nothing.
- **Reasoning:** Fresh context per task and an independent review keep each task's evidence honest.

## 6. Task 1: scaffold, health check, decision log

- **Prompt:** Implement Task 1 from the plan (solution scaffold, `/health`, DECISIONS and this journal).
- **Accepted:** Created `global.json` (SDK 10.0.404, rollForward latestFeature), the `backend/Claims.slnx` solution with `Claims.Domain`, `Claims.Api` and `Claims.Tests`, `ClaimsApiFactory` (InMemory transport, no seed, unique temp SQLite file and documents path, cleaned up on dispose) and `HealthTests`. Test first: `Get_health_returns_200` ran and failed with 404 NotFound (a real failure, not a compile error), then passed after adding `MapGet("/health")`. `dotnet test backend/Claims.slnx`: 1 passed, 0 failed.
- **Challenged or overridden:** Pinned `Microsoft.AspNetCore.Mvc.Testing` to 10.0.16 rather than the floating `10.*` the CLI wrote. Set `launchBrowser` to false in the launch profile, since this is an API. The git repo already existed, so `git init` was skipped.
- **Reasoning:** Reproducible builds; no browser popping up for an API project.

## 7. Task 2: domain model and claim state machine

- **Prompt:** Implement Task 2 from the plan: the `Claims.Domain` types (enums, `Money`, `Claim` aggregate and state machine, `InformationRequest`, events, exceptions, `TriagePolicy`) test first, plus `DependencyRuleTests`. Constraints: money as `long` minor units, business refusals live in the domain, EF-friendly shape (private parameterless constructors, private setters, `_informationRequests`/`_domainEvents` backing fields), no packages in Domain.
- **Accepted:** Wrote 23 tests first (`ClaimTests`, `MoneyTests`, `DependencyRuleTests`) and implemented to the brief. Domain tests' first run was compile-fail only (types did not exist), so it is not behavioural failing-first evidence. The architecture tests were checked deliberately: with `Microsoft.EntityFrameworkCore` added to `Claims.Domain.csproj` and a `DbSet<Claim>` field, both architecture tests FAILED (the assembly reference and the field type were reported); reverted afterwards. Final `dotnet test backend/Claims.slnx --filter "FullyQualifiedName~Domain|FullyQualifiedName~Architecture"`: 23 passed, 0 failed Full `dotnet test backend/Claims.slnx`: 24 passed, 0 failed, no warnings (23 domain/architecture + the Task 1 health test).
- **Challenged or overridden:** The brief says `ProvideInformation` by another claimant "throws" without naming the type. I chose `NotFoundException` (404) over `InvalidClaimTransitionException`, to follow the global rule that a claim not owned by the caller is never revealed. `ApplyTriage` records the resulting reserve (which may be the officer's, not the argument) in the `ClaimTriaged` event. `Version` starts at 0 on submit and increments per mutation. Added blank-question/response validation not listed in the brief.
- **Reasoning:** Keeping refusals in `Claim` means endpoints and persistence stay thin (boundary test). The idempotent, never-overwriting `ApplyTriage` makes late or duplicate async triage messages safe.

## 8. Task 3: persistence, outbox, timeline, concurrency, seeding

- **Prompt:** Implement Task 3 from the plan: EF Core SQLite context, entities (outbox, timeline, documents, notifications, processed messages), a transactional outbox written in `SaveChanges`, optimistic concurrency on `Claim.Version`, idempotent seeding, `Program.cs` wiring; test first.
- **Accepted:** Six tests written first: the four from the brief plus an information-request persistence test and a sample-seed test (idempotent, over-SLA claims). The first run was compile-fail only (`SeedData`/`ClaimsDbContext` did not exist), so it is not behavioural failing-first evidence. After implementing: filter run 6 passed; full `dotnet test backend/Claims.slnx`: 31 passed, 0 failed, no warnings. `Microsoft.EntityFrameworkCore.Sqlite` pinned to 10.0.16. `TimeProvider.System` registered with `TryAddSingleton` and used for the seed clock. `ClaimsApiFactory.Dispose` now clears SQLite pools and deletes the `-wal`/`-shm` sidecars.
- **Challenged or overridden:** All keys use `ValueGeneratedNever()`: the domain assigns its own GUIDs, and EF would otherwise treat a new `InformationRequest` (non-empty key) added to a tracked claim as Modified instead of Added. Seeded outbox rows are marked published so history is not replayed as live traffic. `Claims.Api` gained its missing project reference to `Claims.Domain`. `SaveChanges` (sync) is overridden as well as the async version. The concurrency test loads both contexts before either saves, as the domain would refuse a reload.
- **Reasoning:** Keeps the outbox row and the state change in one transaction, and persistence free of business refusals (it only holds the concurrency token, keys and a unique email index).

## 9. Task 4: demo authentication and role policies

- **Prompt:** Implement Task 4 from the plan: `POST /api/auth/login`, `GET /api/me`, `TokenService`, `CurrentUser`, JwtBearer and the `Claimant`/`Officer` policies; test first. Controller rulings: token times come from the injected `TimeProvider` and validation must use the same one; no inbound claim mapping; enums as strings.
- **Accepted:** Wrote five tests first (the four from the brief plus a test that replaces `TimeProvider` with a fixed 2027 date, logs in and calls `/api/me`). The first run was compile-fail only (`Claims.Api.Auth` did not exist). During implementation the clock test was a genuine failure (401): `JwtBearerOptions.TimeProvider` is not used for lifetime checks by the token handler, and `TokenValidationParameters` has no `TimeProvider`, so I supplied a `LifetimeValidator` over the DI `TimeProvider`. Login takes the email only (demo auth, Assumption 2); unknown email gives a ProblemDetails 401. `MapInboundClaims=false`, `RoleClaimType="role"`, `NameClaimType="sub"`. `ClientForAsync` is an extension on `WebApplicationFactory<Program>` so it also works on `WithWebHostBuilder` factories. Full `dotnet test backend/Claims.slnx`: 36 passed, 0 failed, no warnings.
- **Challenged or overridden:** Pinned `Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.16 and added a direct `Microsoft.Bcl.Cryptography` 10.0.16 reference, because the transitive 10.0.2 triggered a NU1903 high-severity warning. The signing key length is validated on start.
- **Reasoning:** One clock for issue and validate is what lets a later task advance a fake clock 15 days and still get valid tokens.

## 10. Task 5: claimant API (submit, list, detail, respond)

- **Prompt:** Implement Task 5 from the plan: DTOs, `ClaimQueries.GetDetailAsync` (reused by officer endpoints in Task 6), claimant endpoints (submit, mine, detail, respond) and `DomainExceptionHandler`; test first. Controller rulings: respond returns 404 for a claim the caller does not own, `AgeDays` is whole days via `TimeProvider`, officer name comes from Users, money-format errors come from `Money.ToMinor` only.
- **Accepted:** Eight tests written first (the seven from the brief plus an unknown-enum-string case). The first run was compile-fail only (the DTOs did not exist). After implementing, the one genuine failure was the unknown enum string returning 500: the exception handler middleware turned `BadHttpRequestException` into a 500, so the handler now maps it to its own status (400). Full `dotnet test backend/Claims.slnx`: 46 passed, 0 failed, no warnings. Responses are written as `application/problem+json`.
- **Challenged or overridden:** `GetDetailAsync` lets officers see any claim and treats claimants who do not own it exactly like a missing claim (404). The respond endpoint checks ownership before calling the domain. Tests do not assume priority stays Unassessed after submit, because a later task adds async triage. The "mine" test uses its own factory so other tests' claims do not leak in.
- **Reasoning:** Endpoints only orchestrate (load, authorise ownership, one domain call, save, map); every refusal still lives in `Claim`/`Money`.

## 11. Task 6: officer API (queue, pickup, request info, reserve, settle, reject)

- **Prompt:** Implement Task 6 from the plan: the officer queue (filters, paging, High-first then oldest-first) and the command endpoints (pickup, information request, reserve, settle, reject); test first. Controller rulings: parallel pickups must give {200, 409} (fix SQLITE_BUSY at the connection level if it appears, never map SqliteException to 409), the queue test must not depend on a manual triage race, and enums must reject integers.
- **Accepted:** 11 officer tests plus `Submit_with_numeric_enum_returns_400` written first. The first run was compile-fail only (the DTOs did not exist). After implementing, all passed on the first run, so there is no behavioural failing-first evidence. Full `dotnet test backend/Claims.slnx`: 58 passed, 0 failed, no warnings. `Parallel_pickups_exactly_one_succeeds` was run 6 more times in isolation: 6/6 passed, no SQLITE_BUSY seen, so no connection change was needed. Each command goes through one helper: load with `InformationRequests`, one domain call with `currentUser.Id` and `now`, save, return `GetDetailAsync`.
- **Challenged or overridden:** The queue orders in SQL with `c.Priority == High ? 0 : 1` because Priority is a string column. `pageSize` is clamped to 1..100 and page below 1 becomes 1; an unknown `assigned` value is a 400. The queue test uses amounts whose `TriagePolicy.Assess` result is the intended priority (12,000 High, 500 Normal) and applies it with the idempotent `ApplyTriage`, so it stays correct once auto-triage exists. The JSON enum converter now sets `allowIntegerValues: false`.
- **Reasoning:** The concurrency token on `Claim.Version` turns the pickup race into a `DbUpdateConcurrencyException`, which the existing handler already maps to 409, so there is no locking code in the endpoint. The numeric-enum test was not run against the old converter, so it is a regression guard rather than failing-first evidence.

## 12. Task 7: supporting documents (upload and download)

- **Prompt:** Implement Task 7 from the plan: `POST /api/claims/{id}/documents` and `GET /api/claims/{id}/documents/{documentId}`, `DocumentStorage`, and the validation from Assumption 10 (PDF/JPEG/PNG, at most 10 MB, magic bytes); test first. Controller rulings: owner or any officer, everyone else gets 404 (also for a document id from another claim); validation failures are 400; write order is validate, store, domain call, save, with the stored file deleted if the domain call or save fails; the request limit sits just above `MaxBytes` so oversize gets our 400.
- **Accepted:** Six tests written first. The first run was a runtime failure (all six 404 because the route did not exist), not a compile failure. After implementing, all six passed. Full `dotnet test backend/Claims.slnx`: 64 passed, 0 failed, no warnings. Files are stored as `{Guid:N}.bin` under `Documents:StoragePath` (resolved against the content root and created if missing); the uploaded name is only stored as metadata after `Path.GetFileName` and truncation to 255 characters. Declared type must be on the allow-list and match the first bytes.
- **Challenged or overridden:** The request size limit is `MaxBytes` plus 1 MB through `RequestSizeLimit` and `RequestFormLimits` metadata, and the oversize test (10 MB + 1 byte) returned our 400 with no 413, so no test workaround was needed. Antiforgery is disabled on the upload because auth is a bearer token. The orphan clean-up on failure is by code inspection (settled-claim test covers the 409 path but does not assert the file is gone).
- **Reasoning:** Ownership is checked before validation so a non-owner learns nothing, and the claim row is the single place the download looks up, so a document id from another claim is a 404 too.

## 13. Task 8: workload and liability reporting

- **Prompt:** Implement Task 8 from the plan: `GET /api/workload/me`, `/api/workload/team` and `/api/liability/summary` (Officer only), with the fake-clock seam `factory.Clock`; test first. Controller rulings: create clients after advancing the clock, tests apply triage themselves (idempotent `ApplyTriage`), aggregates in SQL with zero-filled breakdowns.
- **Accepted:** Tests written first (liability to the penny, over-SLA after 15 days, team lists both officers plus unassigned, claimant 403 for all three routes). The first run was compile-fail only (`factory.Clock` did not exist). After adding it all passed. Full `dotnet test backend/Claims.slnx`: 70 passed, 0 failed, no warnings. `ByMarket` and `ByType` list every enum value; `ByStatus` lists the three open statuses only (settled/rejected are not liability); empty sets return zeros and null ages.
- **Challenged or overridden:** Adding the fake clock broke an existing test (`Mine_returns_only_callers_claims`, newest-first) because a frozen clock gives identical timestamps, so `Clock` auto-advances 1 ms per read. `AvgDaysToClose` fetches the (SubmittedAt, ClosedAt) pairs of the last 30 days and averages in memory (SQLite cannot average a date difference); oldest-open ages use `OrderBy(...).First` rather than `Min` over the converted column. Closed-last-30-days counts settled and rejected claims.
- **Reasoning:** One SQL `GroupBy`/`Sum` over `*Minor` columns keeps penny totals exact; money is converted with `Money.FromMinor` only at the edge.

## 14. Task 9: event pipeline (outbox dispatcher, in-memory transport, triage and notification handlers)

- **Prompt:** Implement Task 9 from the plan: `EventEnvelope`, `IMessageTransport`, `IEventHandler`, `EventDispatcher`, `OutboxDispatcherService`, `InMemoryTransport`, `TriageHandler`, `NotificationHandler` and the notifications API; test first. Controller rulings: background loops wait on real time (the DI `TimeProvider` is a fake clock in tests and is used for timestamps only); assert `Unassessed` on the POST response body; one shared payload serializer (Web defaults plus string enums) for the outbox writer and the consumers; a fresh DI scope per handler with the side effect and the `ProcessedMessage` marker in one save, and a primary-key race treated as already processed; the duplicate test re-dispatches the real `InformationRequested` outbox row; register the transport only for `Messaging:Transport=InMemory`.
- **Accepted:** Five `EventPipelineTests` written first. The first run was compile-fail only (`Claims.Api.Infrastructure.Messaging` and `NotificationDto` did not exist). I then added the envelope, interfaces, the DTO and a no-op `EventDispatcher` stub: the second run was a genuine behavioural failure, 5 of 5 failing on `Eventually` timeouts (no triage, no published outbox rows, no notifications). After implementing, the filter run passed 5 of 5. `EventJson.Options` in `Infrastructure/Messaging` is now the only payload serializer, so enums in payloads are strings, not ordinals. Final full `dotnet test backend/Claims.slnx`, run 3 times: 75 passed, 0 failed, each time, no build warnings and no log output from the pipeline (no handler failures, nothing on shutdown).
- **Challenged or overridden:** Automatic triage made existing tests racy, because a command and the triage save both bump `Claim.Version`. The first full run failed `PersistenceTests.Information_request_added_after_load_is_persisted` with `DbUpdateConcurrencyException`. Fixed deterministically, with no sleeps: `PersistenceTests` uses a `PersistenceFactory` whose outbox poll interval is `int.MaxValue` ms (they test persistence, not the pipeline), and the submit helpers in `OfficerApiTests`, `ReportingApiTests` and `DocumentApiTests` wait for triage through a new `WaitForTriageAsync` (an `Eventually` on `Priority != Unassessed`) before issuing commands. `ClaimsApiFactory` is no longer sealed and polls every 50 ms. The brief's "one message with the claim reference" is read as one "More information is needed on {Reference}" message, since the `ClaimAssigned` notification also contains the reference. The dispatcher and handlers are registered for every transport; only the transport is chosen by `Messaging:Transport`, and an unknown value fails at startup. Known limitation: the in-memory transport logs and drops a message whose handler throws (for example a triage that loses an optimistic-concurrency race), and the outbox row is already marked published at that point. Service Bus (Task 10) provides retry and dead-lettering.
- **Reasoning:** The marker and the side effect share one transaction, so a redelivery is either a no-op or the first delivery. Only the outbox row says "this event happened", so the outbox writer and the handlers must read the same JSON shape.

### Task 9, fix round 1: retry on optimistic-concurrency conflicts

- **Prompt:** Review findings.
  - A triage save that loses a concurrency race was dropped for good, because the outbox row was already published and the in-memory transport does not retry.
  - No test issued a command before triage.
  - Controller ruling R9: command endpoints retry once on `DbUpdateConcurrencyException` through one shared helper.
- **Accepted:**
  - `EventDispatcher` now re-runs a handler in a fresh scope when it hits `DbUpdateConcurrencyException`, re-checking the `ProcessedMessage` marker, for up to 3 attempts, then rethrows.
  - New `Claims/ClaimCommand.ExecuteAsync`: load, apply, save. On a conflict it clears the tracker, reloads and applies once more. All officer commands, the claimant respond command and document upload use it. Upload still deletes the stored file if the retry also fails.
  - The outbox batch is ordered `ThenBy(Id)`.
  - Two new deterministic tests in `ConcurrencyRetryTests` use an `InterleavingFactory` whose EF `SaveChangesInterceptor`, when armed, makes another writer save the claim between an operation's load and its save:
    - `Command_immediately_after_submit_still_gets_triaged`: an officer pickup lands inside the triage save.
    - `Command_that_loses_a_race_to_triage_is_retried_once`: a document record lands inside a pickup save.
  - Both tests were run before the fix and failed for the expected reasons: the triage test timed out still `Unassessed`, and the pickup returned 409 Conflict instead of 200. After the fix, the covering classes passed (33 of 33).
  - Full suite, 3 runs: 77 passed, 0 failed, each time. No build warnings and no pipeline log output.
  - `Parallel_pickups_exactly_one_succeeds` still gives {200, 409}.
- **Challenged or overridden:** Nothing. The interceptor hook was chosen over a natural race because the natural window is a few milliseconds and would not fail reliably without the fix.
- **Reasoning:** The domain re-validates on reloaded state, so one retry turns a spurious conflict with background triage into success, while a real conflict still ends in 409.

## 15. Task 10: Azure Service Bus transport and local emulator

- **Prompt:** Implement Task 10 from the plan: `EnvelopeSerializer`, `ServiceBusMessageMapper`, `ServiceBusTransport`, `ServiceBusConsumerService`, `ServiceBusOptions`, the `onlyHandler` filter on `EventDispatcher`, `docker-compose.yml`, the emulator `Config.json` and `appsettings.ServiceBus.json`; test first. Controller rulings: the serializer reuses `EventJson.Options`; the consumer never waits on the DI `TimeProvider`; processors start in `ExecuteAsync` and are stopped and disposed quietly on shutdown; `InMemoryTransport` is not registered for ServiceBus; an empty connection string fails at startup.
- **Accepted:** Three tests written first (serializer round trip, mapper fields, `onlyHandler` runs just that handler). The first run was compile-fail only (`EnvelopeSerializer`, `ServiceBusMessageMapper` and the `onlyHandler` parameter did not exist). After implementing, the full `dotnet test backend/Claims.slnx` gave 80 passed, 0 failed, and `dotnet build` gave 0 warnings. `Azure.Messaging.ServiceBus` is pinned to 7.21.0. Mapping: MessageId = EventId (duplicate detection), SessionId = ClaimId (per-claim order), Subject = EventType (filters). The consumer runs one session processor per subscription with auto-complete off, completes on success and abandons on failure; the broker dead-letters after 10 deliveries.
- **Challenged or overridden:** This implements the human's override of the brief, which names Kafka (Assumption 13 in `docs/DECISIONS.md`): Service Bus gives sessions, per-consumer subscriptions, dead-lettering and duplicate detection without building them, and Kafka stays swappable behind `IMessageTransport`. **Not verified: the Service Bus path was compiled and unit-tested but not run end-to-end.** Docker is not installed and there is no Azure namespace, so Step 5 (emulator run, triage within about 2 s, dead-lettering of a failing notification handler) did not run. The emulator `Config.json` was written from memory of the schema (`UserConfig.Namespaces[].Topics[].Subscriptions[].Rules[]`, `SqlFilter.SqlExpression`) and must be validated against the emulator docs before the first run. Known gap: a subscription mapped to an unknown handler name would complete messages without handling them.
- **Reasoning:** Per-subscription copies mean each consumer has its own retries and dead-letter queue, and the idempotent dispatcher turns at-least-once delivery into effectively-once side effects.
