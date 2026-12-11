# Decisions

## Architecture

- **Modular monolith** with a transactional outbox, SQLite storage and a pluggable `IMessageTransport` (InMemory by default, Azure Service Bus optional).
- **Where a rule lives (the boundary test).** If a product owner could change a refusal, a default, a choice or an order of steps, it is a business decision. It belongs in `Claims.Domain` as a method on `Claim` or in `TriagePolicy`, and it throws `ClaimValidationException` or `InvalidClaimTransitionException`. Persistence only protects stored data: concurrency tokens, required columns, keys, and `DbUpdateException`/`DbUpdateConcurrencyException`. Persistence must never hold a business refusal. Endpoints only orchestrate: they load, authorize ownership, call one domain method, save and map the result. There is deliberately no command/handler (CQRS) layer, because the time box rules it out and nothing is shared between operations that would need one.
- **Clean Architecture, lite.** Dependency rule enforced by a test, an `Infrastructure/` folder, no repositories and no extra projects. See ADR 10 below.
- **Commands retry once on concurrency conflict (R9).** Async triage and officer/claimant commands both bump `Claim.Version`. A command whose save hits `DbUpdateConcurrencyException` discards its tracked changes, reloads the claim and re-runs the domain method once (`ClaimCommand.ExecuteAsync`). The domain re-validates on fresh state, so a genuine conflict (for example two pickups) still returns 409. Event handlers retry the same way, up to 3 attempts, in a fresh scope.

## Assumptions

1. **Six markets** = `UK, IE, FR, DE, ES, NL`. All money is in one **reporting currency, GBP**. FX is out of scope and listed under future work.
2. **Auth is demo-grade.** Login by picking a seeded user email (no password), and the API issues a signed JWT that carries a role claim. Real IdP (Entra ID/OIDC) is future work.
3. **Roles:** `Claimant` and `ClaimsOfficer`. There is no separate Manager role: every officer can see the team workload and the liability dashboards.
4. **Lifecycle:** `Submitted → UnderReview → (InformationRequested ⇄ UnderReview) → Settled | Rejected`. "Approve" and "pay" are collapsed into **Settle**.
5. **Pickup** = an officer assigns an *unassigned, Submitted* claim to themselves. Reassignment is future work.
6. **Reserve** (estimated liability) is initially set by async triage to the claimed amount. Officers can adjust it. **Outstanding liability** = the sum of reserves on open claims (not Settled/Rejected).
7. **Triage rule:** priority is `High` when the claimed amount is ≥ £10,000 or a motor claim involves a third party. Otherwise it is `Normal`.
8. **The settlement amount** must be > 0 and ≤ the claimed amount.
9. **SLA:** an open claim is "over SLA" when more than **14 days** have passed since submission.
10. **Documents:** PDF/JPEG/PNG only, ≤ 10 MB each, stored on local disk.
11. **Live updates** use polling (claim detail every 3 s while triage is pending, notifications every 15 s). SSE/SignalR is future work.
12. **Schema** is created with `EnsureCreated()` at startup. EF migrations are future work.
13. **Azure Service Bus is used instead of Kafka (a deliberate deviation from the brief, which names Kafka).** The reasons:
    - The workload is commands and integration events that need per-message retry, dead-lettering, per-claim ordering (sessions) and duplicate detection. Service Bus provides all of these, whereas Kafka would need them built.
    - We have no need for log replay or very high throughput.
    - It is a managed service on Azure.

    The trade-off: no long-retention replay, and the code is tied to the broker. This is contained behind `IMessageTransport`, so a Kafka transport is a single new class. ARCHITECTURE section 6 maps each Kafka concept onto its Service Bus counterpart.
14. **Single tenant: one insurer.** The brief describes a centralised platform for one regional insurer, so there is no tenant boundary: no `TenantId`, no per-tenant query filters, and claim references are unique across the whole system. **Market** is a field on each claim used for filtering and liability breakdowns. It is not an isolation boundary, and every officer can work every market (Assumption 3). The only data isolation is per claimant: a claimant sees only their own claims, documents and notifications (ADR 13).
    - *Revisit when:* the platform is offered to several unrelated insurers. That would need a `TenantId` on `Claim`, `User`, `Document` and `Notification`, the tenant taken from the token, EF global query filters, references unique per tenant, and the tenant carried on outbox messages. Restricting officers to their own markets is a different need: it is a permission rule (a market claim on the officer, checked in the queue query and in pickup), not tenancy.


## Decision records

Each record: context, decision, consequences. The assumptions above are the product-level decisions; these are the technical ones.

### ADR 1. SQLite rather than Postgres or SQL Server

- **Context:** Needs to run with `dotnet run` on any machine within a 2-3 hour box, with no database server to install.
- **Decision:** EF Core with SQLite, file at `App_Data/claims.db`.
- **Consequences:** Zero setup and fast tests (each test factory gets its own temp file). SQLite cannot `SUM` decimals and has weak date support, which drove ADR 2 and the `DateTimeOffsetToBinaryConverter`. One writer at a time. Concurrent writes are handled with optimistic concurrency (ADR 9), not locks.
- **Revisit when:** more than one API instance, or real load. Move to Postgres (the EF model ports directly) and replace `EnsureCreated` with migrations (ADR 3).

### ADR 2. Money as `long` minor units

- **Context:** Liability reporting sums money in SQL. EF Core SQLite cannot `SUM` `decimal`. Floating point is wrong for money.
- **Decision:** Store pence as `long` in `*Minor` columns. The API exposes `decimal` with at most 2 decimal places and rejects more with 400. Conversion happens only at the edge (`Money.ToMinor`, `Money.FromMinor`). Single reporting currency GBP (Assumption 1).
- **Consequences:** Exact penny totals aggregated in the database. Cost: a conversion layer and the need to keep minor units out of the UI (the API contract is decimal). The generated OpenAPI schema first typed decimals as `number | string`; a schema transformer now emits plain numbers so the frontend gets `number`.
- **Revisit when:** multi-currency is needed (store currency per amount and an FX source).

### ADR 3. `EnsureCreated` rather than migrations

- **Context:** Demo database, created fresh, no deployed data to preserve.
- **Decision:** `EnsureCreated()` at startup plus idempotent seeding (Assumption 12).
- **Consequences:** Nothing to run. Any model change needs the `App_Data` folder deleted. Not acceptable for production.
- **Revisit when:** the first deployed environment. Add EF migrations with Postgres.

### ADR 4. Demo JWT authentication

- **Context:** The challenge needs role-based experiences, not an identity product.
- **Decision:** Login by email only, for four seeded users; the API signs an HS256 JWT with `sub`, `email`, `name` and `role`. The signing key is not committed: it comes from user-secrets or `Jwt__SigningKey` (ADR 15). Token lifetime is validated against the DI `TimeProvider` (so tests can move the clock) and fails closed if `exp` or `nbf` is missing. Only HS256 is accepted.
- **Consequences:** Trivially demoable and testable. Anyone can log in as anyone. Not secure.
- **Revisit when:** real use. Entra ID or another OIDC provider, roles from groups or claims, signing keys from a vault.

### ADR 5. Polling rather than SSE or SignalR for live updates

- **Context:** Async triage and notifications must show up in the UI without a manual refresh.
- **Decision:** The SPA polls: claim detail every 3 s while triage is pending (stops once assessed, gives up after 20 polls with a "taking longer than expected" message, survives transient errors and has a per-request timeout), notifications every 15 s while logged in.
- **Consequences:** No long-lived connections, no extra server infrastructure, trivial to test with fake timers, works through any proxy. Cost: latency up to the interval and constant small traffic.
- **Revisit when:** many concurrent users or a need for instant updates. Server-sent events or SignalR fed from the same event handlers.

### ADR 6. In-memory transport as the default, Service Bus as an option

- **Context:** No Docker or Azure on the development machine, and every automated test must run anywhere.
- **Decision:** `IMessageTransport` with two implementations selected by `Messaging:Transport`: `InMemory` (default, an in-process channel) and `ServiceBus`. The outbox, dispatcher and handlers are identical for both.
- **Consequences:** The whole pipeline is tested without a broker. The in-memory transport has weaker guarantees (see ADR 11). One test, `ServiceBusDeadLetterTests`, exercises the real transport: it starts the emulator with Testcontainers, using the repository's `Config.json`. Docker is still optional, so that test is a `[DockerFact]`: skipped when no Docker engine is found, and forced (failing if Docker is missing) with `CLAIMS_REQUIRE_DOCKER=1`. It has not yet run against a live emulator, so the Service Bus path is still not verified end to end (README).
- **Revisit when:** a CI pipeline with Docker exists. Run it there with `CLAIMS_REQUIRE_DOCKER=1`, so that a skip cannot hide a regression, and add a session-ordering test.

### ADR 7. Azure Service Bus rather than Kafka

Extends Assumption 13 (the deliberate deviation from the brief).

- **Context:** The brief names Kafka. The workload is commands and integration events that need per-message retry, dead-lettering, per-claim ordering and independent consumers.
- **Decision:** Azure Service Bus, topic `claim-events`, subscriptions `triage` and `notifications`.
  - **Ordering:** sessions (`SessionId` = claim id) rather than partitions keyed by claim id. Ordering per claim without sizing partitions or worrying about rebalancing.
  - **Fan-out:** one subscription per consumer rather than a consumer group. Each subscription has its own copy, retry counter and dead-letter queue, and SQL filters on `Subject` select events.
  - **Reliability built in:** lock, abandon and redelivery, dead-letter after 10 deliveries, and duplicate detection on `MessageId` (= outbox event id), which absorbs the re-send after an outbox retry. Kafka would need retry topics, a dead-letter topic and application-level dedup.
  - **What Kafka does better:** long retention and replay (rebuilding a read model or a new consumer from history), very high throughput, a larger ecosystem. None is needed here.
- **Consequences:** Less plumbing. Cost: no replay, and coupling to Azure. The coupling is contained behind `IMessageTransport` plus the mapper and the consumer service.
- **How to switch back to Kafka:** implement `IMessageTransport` for a Kafka producer (key = claim id, so partition order per claim), run one consumer group per current subscription that calls `EventDispatcher.DispatchAsync(envelope, ct, onlyHandler: ...)`, handle retries and a dead-letter topic yourself, and add a `Messaging:Transport` case in `Program.cs`. The outbox, dispatcher, handlers and idempotency markers do not change.
- **Kafka concept mapping:** ARCHITECTURE section 6 ("Kafka concepts mapped to this design") covers topic, consumer group, partition key, offsets, retry and dead-letter topics, idempotence and replay, one by one.
- **Status:** compiled and unit-tested. Dead-lettering after 10 deliveries has an emulator-backed test (ADR 6) that has not yet run with Docker, so the path has never run against a live broker (README "not verified").

### ADR 8. Idempotent consumers

- **Context:** Outbox plus broker delivery is at-least-once: a crash after publishing but before marking the row, or a broker redelivery, duplicates a message.
- **Decision:** `EventDispatcher` records `(EventId, handler name)` in `ProcessedMessage` in the same `SaveChanges` as the handler's side effect. A duplicate is skipped. A primary-key race between two deliveries is treated as already processed. `Claim.ApplyTriage` is also idempotent in the domain (it only acts while `Unassessed`).
- **Consequences:** Effectively-once side effects without distributed transactions. Cost: one extra row per handled event per handler.

### ADR 9. Optimistic concurrency and a single retry

- **Context:** Async triage and user commands both modify a claim, so a user's second action right after submit can collide with triage.
- **Decision:** `Claim.Version` is a concurrency token. Command endpoints (claimant, officer, upload) retry once on `DbUpdateConcurrencyException` by clearing the tracker, reloading and re-running the domain method; event handlers retry up to 3 times in a fresh scope.
- **Consequences:** No spurious 409 for "submit then act". The domain re-validates on fresh state, so real conflicts (two officers picking up the same claim) still return 409. Cost: the retry could mask a lost update only where the domain would accept the action on the new state.

### ADR 10. Clean Architecture, lite

- **Context:** A modular monolith built in a 2-3 hour time box, with a rich domain and a need to keep it testable and free of infrastructure.
- **Options:**
  1. The two current projects (`Claims.Domain`, `Claims.Api`) with no enforcement.
  2. Lite: the same two projects, a test-enforced dependency rule and an `Infrastructure/` folder inside the API project.
  3. Full four-project Clean Architecture (Domain, Application, Infrastructure, Api) with repositories and unit-of-work ports.
- **Decision:** Option 2.
- **Consequences:** The domain stays isolated and testable without spending time on layer plumbing: `DependencyRuleTests` fails the build if the domain references infrastructure. Cost: feature slices depend on EF Core directly (`ClaimsDbContext` is the unit of work and the query source) and the API project holds both application and infrastructure code, separated by folders and the rule. Option 3 would have added roughly 15-25 files, brought back the handler layer rejected in ADR 12, and repositories over `DbContext` only forward calls while reporting queries would bypass them.
- **Revisit when:** a second host process (for example a Service Bus worker) needs the same use cases. Then extract a `Claims.Application` project shared by the API and the worker, and move `Infrastructure/` into a `Claims.Infrastructure` project.

### ADR 11. Known limitations of the event pipeline

- **Single outbox poller.** `OutboxDispatcherService` assumes one running instance. Two instances would both read the same unpublished rows and double-publish. Duplicate detection (Service Bus) and the idempotent consumers make that harmless for correctness, but ordering across instances is not guaranteed. Fix: lease or claim rows (`UPDATE ... WHERE PublishedAt IS NULL` with a lock token), or run exactly one relay.
- **In-memory transport can lose messages.** The outbox row is marked published as soon as the envelope is written to the in-process channel, and there is no retry or dead-letter. So a message is lost for good if it is still in the channel when the host stops, if a handler fails with anything other than a concurrency conflict, or if it loses the dispatcher's concurrency retries. With Service Bus the broker redelivers and dead-letters instead.
  - *Recovered:* triage. On every start (not during OpenAPI generation) `TriageSweep` re-triages open claims still `Unassessed` through the normal save path, so `ClaimTriaged` is still emitted (timeline + outbox) and the reserve no longer stays at £0. It is idempotent (`ApplyTriage` is a no-op once triaged). Recovery happens at the next restart, not immediately.
  - *Not recovered:* the notifications carried by a dropped message (assignment, information requested/provided, settled, rejected). The claim state is correct; the bell entry is simply missing.
- **Stalled publishes block every claim's events.** The relay publishes in global `OccurredAt` order (then `Id`) and on a publish failure the batch stops, so a claim's events stay ordered, but one poisoned row holds up *all* claims' events behind it, not only its own claim's. Attempts are counted but there is no ceiling, no parking of a permanently failing row and no lag alert. Fix: block per claim (skip later rows of the failing claim only), park after N attempts, alert on outbox lag. The `Id` tiebreaker is a random GUID, so events with identical timestamps are ordered arbitrarily rather than causally; commands now read the clock on each retry attempt, so a retried command is stamped after the write it lost to. An insertion-sequence column is the causal fix.
- **Why the in-memory publish stays asynchronous (review finding M1, deferred).** Making in-memory publish synchronous would make it at-least-once and remove the sweep, but with the current global-order relay a persistently failing handler would then block every event on the platform. Next step: make in-memory publish synchronous together with per-claim blocking and parking of failing rows; then the startup sweep can go.
- **Broker down at startup stops the host** (the session processors fail to start). Documented rather than handled.

### ADR 12. Where rules live: thin endpoints, rich domain, no CQRS handlers

Records the boundary test in the Architecture section above.

- **Context:** Business rules must be changeable, testable and not scattered across endpoints and persistence.
- **Decision:** If a product owner could change a refusal, a default, a choice or an order of steps, it is a business decision and lives in `Claims.Domain` (methods on `Claim`, `TriagePolicy`), throwing `ClaimValidationException` or `InvalidClaimTransitionException`. Persistence only protects stored data (concurrency tokens, required columns, keys) and never holds a business refusal. Endpoints orchestrate only: load, authorise ownership, call one domain method, save, map the result.
- **Why no command/handler (CQRS) layer:** an in-house CQRS slice playbook was considered and rejected in the journal. In this codebase each endpoint already is the use case (a few lines around one domain call), nothing is shared between operations that a handler layer would need to host, and the time box rules out the ceremony. Reads are plain EF queries in `ClaimQueries` and the reporting classes.
- **Consequences:** Rules are unit-testable without HTTP or a database (`ClaimTests`). Cost: endpoints know about `ClaimsDbContext`. Where a rule needs persisted data across claims the endpoint or query still has to gather it.

### ADR 13. 404 rather than 403 for ownership

- **Context:** Telling a claimant "forbidden" on someone else's claim confirms that the claim exists.
- **Decision:** A claim, document or notification the caller does not own is reported exactly like a missing one: 404. 403 is reserved for the wrong role. This is enforced in the domain too (`ProvideInformation` by another claimant throws `NotFoundException`).
- **Consequences:** No existence leak. Cost: slightly harder debugging, since a wrong-owner request and a typo look the same.

### ADR 14. The reserve is internal to officers

- **Context:** The reserve is the insurer's estimate of its liability. Showing it to the claimant (directly, or through timeline text such as "reserve £12,000.00" or "Reserve adjusted from ... to ...") discloses a negotiating position.
- **Decision:** The read side shapes the response by caller (`ClaimQueries`): for a claimant the summary's `reserve` is `null`, `ReserveAdjusted` timeline entries are omitted and the `ClaimTriaged` entry reads "Claim assessed". Officers get the full internal view. The stored timeline keeps the internal wording; only the mapping differs.
- **Consequences:** `ClaimSummaryDto.reserve` is nullable in the contract. A future claimant-facing event must be checked against this rule in the same place.

### ADR 15. Secrets come from user-secrets or the environment, never from committed config

- **Context:** A scoring pass flagged the JWT signing key committed in `appsettings.json`. Even a demo key teaches the wrong habit, and it is easy to carry into a real deployment, where anyone holding the repository could forge tokens for any role (AI journal entry 26).
- **Decision:** `appsettings*.json` holds no secrets. `Jwt:SigningKey` comes from `dotnet user-secrets` (the API project has a `UserSecretsId`) or from the environment variable `Jwt__SigningKey`. The same applies to a real Service Bus connection string. `CreateBuilder` reads user-secrets only in Development, so `Program.cs` also reads them in the local `ServiceBus` environment, then re-adds environment variables and the command line so those still win. A missing key or one shorter than 32 bytes fails startup, and the message names both ways to set it. The build-time OpenAPI export skips that check, because it issues no tokens, so a clean clone builds without any secret. Tests set their own key in `ClaimsApiFactory`.
- **Consequences:** Every first run needs one `user-secrets` command (README "Run"). Two tests guard the rule: `Committed_appsettings_carry_no_signing_key` and `Startup_fails_with_a_clear_message_when_the_signing_key_is_missing`. Rejected alternatives: committing a placeholder key, which would only move the problem, and generating a random key at startup, which would silently invalidate every token on restart and hide misconfiguration in a multi-instance deployment.
- **Revisit when:** deployed. Read the key from Key Vault (or replace HS256 with an identity provider's signing keys, ADR 4), and use managed identity for Service Bus instead of a connection string.

## Known limitations and deferred review findings

Things found in review or knowingly left out, none blocking the demo:

- Business gaps: no reassignment, no manager role, no multi-currency, no real identity provider (Assumptions 1 to 5); single tenant, with no restriction of officers to markets (Assumption 14).
- Domain: submit does not validate that enum values are defined (the JSON layer already rejects unknown strings and integers); the incident-date check uses the UTC date.
- API: the JWT 401 challenge has an empty body; login email match is case-sensitive; `CurrentUser` would throw (500) on an unauthenticated route; queue filters, paging and invalid `assigned` have thin test coverage; the OpenAPI document does not list 400 on the queue; the OpenAPI document and Scalar UI are exposed unconditionally (gate behind `IsDevelopment()` in production).
- Documents: request-size attributes may be a no-op for minimal APIs (our own 400 fires first, the framework default still bounds the body); a partial file can remain if the copy fails mid-way; the form is buffered before the ownership check; no `nosniff` header; files are on local disk with no virus scan.
- Frontend: late poll responses can overwrite fresher data, and queue loads have no cancellation. (`en-GB` locale data is now registered, and the initial bundle is about 317 kB after lazy-loading, AI journal entry 25.)
- Tests: no assertions for settle/reject rules on boundary SLA days or 30-day exclusion with data. The one Service Bus integration test (dead-lettering, ADR 6) has not yet run against a live emulator; there is no session-ordering test and no CI pipeline that would run it with `CLAIMS_REQUIRE_DOCKER=1`. Reading user-secrets in the `ServiceBus` environment (ADR 15) is not covered by a test.
- Startup: when the signing key is missing, the startup block (database creation, seeding, triage sweep) runs before `ValidateOnStart` fails, so a misconfigured first start still creates `App_Data/claims.db`. This is harmless, because the next start reuses it.
