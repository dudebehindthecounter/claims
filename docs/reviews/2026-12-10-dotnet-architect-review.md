# Architectural Review: Claims platform backend (`feat/claims-platform` @ `8f45da2`)

Scope: `backend/src/Claims.Domain`, `backend/src/Claims.Api`, `backend/tests/Claims.Tests`, and how well `docs/DECISIONS.md`, `docs/ARCHITECTURE.md` and `docs/API.md` describe and defend the code.

Verification done for this review (in a scratch copy exported with `git archive HEAD`; the working tree and git state were not touched):
- `dotnet test`: **99/99 passed** in about 10 s.
- The rebuilt `docs/openapi.json` is byte-identical to the committed one, so the contract is in sync.
- Build with `EnforceCodeStyleInBuild` and IDE0005/IDE0060 raised to warnings: 6 unused usings and 1 unused parameter (see finding m1).
- Merge safety: `main` (`cdb8887`) is the merge base, so merging into `main` is a fast-forward. There is no 3-way merge risk.

Taken as given (the brief's constraints, not findings): Service Bus instead of Kafka, demo JWT auth, SQLite with `EnsureCreated`, and Service Bus covered only by unit tests. I still say below what each one costs and how I would defend it.

---

## Summary

This is a strong submission for the time box. The `Claim` aggregate is rich and enforces its own invariants. State changes and their events are saved in one transaction (a real transactional outbox). Consumers are idempotent, and the idempotency marker is saved in the same transaction as the side effect. Concurrency is handled on purpose, and the race tests are deterministic. The ADRs are unusually honest: most of what I found is already listed as a known limitation. I found nothing that blocks the ship.

The three things that matter most:
1. **The default transport acknowledges a message before handling it.** The in-memory transport marks the outbox row published as soon as the message is in the channel. A failed handler or a shutdown therefore loses the message, and that loss is the root cause of a compensating mechanism (`TriageSweep`) and of a known-lost-notifications limitation. One small change removes all three.
2. **Making triage async costs more than the docs admit.** Between submit and triage the claim's reserve is £0, so outstanding liability is understated. The code uses 0 to mean "not yet set", which causes the documented bug where triage overwrites a reserve an officer set to 0 on purpose.
3. **The docs claim seams the code does not have yet.** "Domain events are the only coupling between claims and notifications" is not true: the notification handler queries the `Claims` table. The layer diagram's arrow also points the wrong way. Panels probe exactly these claims.

Separately, expect hard questions on **currency**: five of the six markets use EUR, yet every amount is summed as GBP. Also expect questions on **claim reference uniqueness**: a 32-bit reference with no unique index.

---

## Strengths

- **Rich domain, invariants in the aggregate.** `Claim.cs` has private setters and one method per business action. Each method checks its own state (`Settle` only from `UnderReview`, `RequireAssignedOfficer`, closing cancels open requests). No business rule leaks into endpoints or persistence, which is what ADR 12's "boundary test" promises. `ClaimTests` exercises the rules without HTTP or a database.
- **Correct transactional outbox.** `ClaimsDbContext.CaptureDomainEvents` (`ClaimsDbContext.cs:236-262`) turns domain events into outbox rows and timeline rows inside the same `SaveChanges`. Because the timeline is a projection written in the same transaction, it can never disagree with the claim.
- **Idempotency at the right granularity.** `EventDispatcher` keys on `(EventId, handler)`, saves the marker together with the side effect, runs each handler in its own DI scope, and treats a primary-key race as "already processed" (`EventDispatcher.cs:46-78`).
- **Concurrency handled on purpose.** `Version` is a domain-incremented concurrency token, covering child changes too because `Touch` runs on every mutation. Commands retry once and handlers retry up to three times. `InterleavingFactory` makes the race deterministic, which most candidates never get to.
- **Fail-closed configuration.** `ServiceBusOptionsValidator` refuses a subscription mapped to an unknown handler. The JWT setup requires `nbf` and `exp`, accepts only HS256 and uses the injected `TimeProvider`.
- **`TimeProvider` everywhere**, a `FakeTimeProvider` in tests, and a sensible comment on why the poll loop deliberately uses real time.
- **Contract discipline.** The OpenAPI document is generated at build time and verified in sync. It uses RFC 7807 errors, string enums with integers rejected, and money as decimals at the edge and minor units inside.
- **Privacy thinking.** 404 is returned instead of 403 for someone else's resource (ADR 13), and the reserve is hidden from claimants (ADR 14).
- **ADR quality.** Each ADR gives context, decision, consequences and a "revisit when". ADR 11 lists the pipeline's limitations openly. That honesty will score well, provided the walkthrough does not contradict it (see M4).

---

## Findings

Severity: 🔴 Critical (ship-blocker), 🟠 Major, 🟡 Minor. Each finding is tagged **[Fix before submission]** or **[Walkthrough / future]**.

There are no 🔴 findings.

### M1. The in-memory transport acknowledges before handling, which forces a compensating sweep. Severity: 🟠 Major. [Fix before submission if time allows (S); otherwise lead with it in the walkthrough]
**Where:** `Infrastructure/Messaging/InMemoryTransport.cs:19, 27-36`; `Handlers/TriageSweep.cs`; `Program.cs:110-111`; DECISIONS ADR 11 ("In-memory transport can lose messages").
**Principle:** messaging delivery semantics; YAGNI (a compensating mechanism that exists only because of an avoidable weakness).

- **Problem:** `PublishAsync` writes to a channel and returns at once, so `OutboxDispatcherService` marks the row `PublishedAt` before any handler has run. If a handler fails with anything other than a concurrency conflict, or the host stops while messages are queued, those messages are gone. The default transport, the one the demo and every test run on, is therefore at-most-once. It also sits on top of an outbox whose whole purpose is at-least-once. The consequences are a startup `TriageSweep` that runs on every boot, including in Service Bus mode where it is not needed, and a documented "lost notifications are not recovered". There is a second effect: because `DispatchAsync` loops over handlers, a throwing `TriageHandler` aborts the loop and the `NotificationHandler` never sees that envelope.
- **Approach:** In-process, the "broker" can simply be the handler. Make the in-memory publish synchronous, so the outbox row is marked published only after every handler has committed.
- **Implementation mapping:**
  - `InMemoryTransport.PublishAsync` becomes `=> dispatcher.DispatchAsync(envelope, ct)`. Drop the `BackgroundService`, the channel and its `AddHostedService` registration. A handler failure now throws inside the outbox loop, the row stays unpublished with `Attempts++`, and the next poll retries it. Handlers that already succeeded are skipped by their `ProcessedMessage` marker, so the retry is safe.
  - Delete `TriageSweep` and its call in `Program.cs`, or at least run it only for the in-memory transport. Rewrite the ADR 11 bullet as "in-memory transport is at-least-once via the outbox; no dead-letter".
  - The `IMessageTransport` contract ("a completed task means the broker has accepted it") still holds.
- **Flow:**
  - Today: triage throws on a transient SQLite `BUSY`. The message is logged and dropped, the claim stays `Unassessed` with a £0 reserve until the next restart, and its notifications are lost for good.
  - After the change: the same failure leaves the outbox row unpublished. 500 ms later the poller retries it, triage succeeds, and notifications already sent are skipped by their markers.
- **Trade-off to say out loud:** a handler that always fails now blocks the outbox. That is the poison-row problem in M3, which needs fixing for Service Bus anyway, so the two fixes compose.

### M2. Async triage leaves a £0-reserve window, and 0 doubles as "not yet set". Severity: 🟠 Major. [Fix the sentinel before submission (S); the async-versus-sync framing is a walkthrough point]
**Where:** `Claims.Domain/Claim.cs:77-83` (`ApplyTriage`, line 81 `if (ReserveAmountMinor == 0)`), `Claim.cs:120-128` (`AdjustReserve` allows 0); `TriagePolicy.cs:8-13`; DECISIONS Assumption 6 and the ADR 11 "Reserve overwritten by triage" bullet; ARCHITECTURE §6 table.
**Principle:** DDD (an explicit state instead of a magic value); fan-out correctness; justifying sync versus async.

- **Problem:**
  1. *Sentinel conflation.* `ReserveAmountMinor == 0` answers two questions at once: "has nobody set a reserve yet?" and "did an officer decide the exposure is nil?". Here is the sequence. A claim is submitted. An officer picks it up before triage runs: there is a 500 ms poll window, and with a stuck outbox or the at-most-once in-memory transport the gap can last until a restart. The officer sets the reserve to 0. Triage then replaces it with the full claimed amount, silently. ADR 11 documents this, but a panel will ask why a three-line, documented financial-correctness bug shipped.
  2. *Liability understated until triage.* `/api/liability/summary` counts a just-submitted claim with a £0 reserve until triage runs. In this design the reserve is the liability measure.
  3. *Is async earning its keep?* `TriagePolicy.Assess` is a pure, microsecond function of data the request already holds. Making it async pulls in the 3 s UI polling, the "Assessing" state, the concurrency retries on every command (ADR 9 exists mostly because of triage), and the startup sweep. ARCHITECTURE §6 justifies it with "a real insurer would call rules engines or external scoring". That is a fair argument, but it is future-proofing that the current code pays for today.
- **Approach:** Separate the default reserve from the assessment. Set the initial reserve when the claim is submitted, so liability is correct from the first moment, and keep priority (or future fraud scoring) asynchronous. Model "who set the reserve" explicitly.
- **Implementation mapping:**
  - The minimal fix (S): add `bool ReserveSetByOfficer` (or `DateTimeOffset? ReserveAdjustedAt`) to `Claim`, set it in `AdjustReserve`, and make `ApplyTriage` change the reserve only when it is false. Add a domain test named for the scenario ("officer sets reserve to 0 before triage; triage keeps 0").
  - The better fix (S-M): in `Claim.Submit`, set `ReserveAmountMinor = ClaimedAmountMinor`. `ApplyTriage` then sets only the priority, plus the reserve only if a future policy produces a different figure and the officer has not adjusted it. `ClaimTriaged` keeps carrying the reserve. This closes the understatement window and deletes the sentinel.
- **Flow:**
  - Today: submit £12,000, pick up, set reserve to £0, triage arrives, and the reserve is £12,000 again. Liability shows £12,000 that nobody approved.
  - After the fix: the reserve stays at £0, the timeline shows the triage with priority High, and liability is correct at every point.
- **Walkthrough line:** "Triage is async because in production it calls external scoring. The default reserve is not an assessment, so it is set synchronously; liability is never understated."

### M3. The outbox has global head-of-line blocking and no poison-row parking. Severity: 🟠 Major. [Walkthrough / future (M); documented in ADR 11]
**Where:** `Infrastructure/Messaging/OutboxDispatcherService.cs:24-41`.
**Principle:** messaging failure modes; scalability.

- **Problem:** When a row fails to publish, the loop stops (`break`), and the next poll fetches the same oldest row first. One permanently failing row, for example a message over Service Bus's size limit or a serialization bug, therefore stops **every** claim's events, not only that claim's. `Attempts` keeps growing with no ceiling and no alert. The stated reason is per-claim ordering, but the implementation enforces global ordering, which is stricter and more fragile than the guarantee needs. Once M1 is in place, the in-memory path has the same behaviour.
- **Approach:** Block per claim, not globally, and park rows after N attempts.
- **Implementation mapping:**
  - When a row fails, record its `ClaimId` in a per-batch "blocked" set and `continue`, skipping later rows of that claim but publishing other claims' rows. This keeps per-claim order, which is the real guarantee.
  - At `Attempts >= MaxPublishAttempts`, set a `ParkedAt` column and log an error or emit a metric. The query becomes `WHERE PublishedAt IS NULL AND ParkedAt IS NULL`, ideally ordered by a sequence (see m2), with a composite index `(PublishedAt, ParkedAt, Sequence)`.
  - Expose the outbox lag (the oldest unpublished row's age) as a health or metric signal. The walkthrough already lists "metrics and alerts on outbox lag".
- **Flow:** Today one bad row freezes all triage and notifications platform-wide. After the change, only that claim's stream waits, the row parks after N tries, and someone gets an alert.
- **Docs:** `WALKTHROUGH.md:76` says "the relay retries and keeps per-claim order". Add "a stuck row currently blocks all claims (ADR 11)" so the talk track does not overclaim.

### M4. The docs claim seams the code does not have yet. Severity: 🟠 Major for the panel. [Fix before submission (S): either the code or the wording]
**Where:**
- `ARCHITECTURE.md:255` and `WALKTHROUGH.md:22`: "domain events as the only coupling between claims and notifications … it already communicates only through events".
- `Handlers/NotificationHandler.cs:26-29`, which runs `db.Claims…Select(c => new { c.Reference, c.ClaimantId })`.
- `Claims.Domain/Events.cs:22`: `ClaimAssigned` carries no `ClaimantId` or `Reference`.
- `ARCHITECTURE.md:60-65`: the diagram draws `INF --> EP`, and the text says "Dependencies point inward".

**Principle:** bounded contexts and modular-monolith boundaries; accuracy of the docs.

- **Problem:**
  - *Notifications are not decoupled.* The notification handler reads the claims table through the shared `ClaimsDbContext`, and writes its own table through that same context. To extract notifications as the docs suggest, you would first have to change the events (event-carried state transfer) or add a synchronous call back to claims. A panellist who opens `NotificationHandler.cs` disproves the claim in ten seconds.
  - *The layer diagram is wrong.* The code depends the other way. Every slice imports `Claims.Api.Infrastructure.Persistence`, while `Infrastructure` imports no slice. That is ADR 10's honest trade-off ("feature slices depend on EF Core directly"), but the diagram and "dependencies point inward" describe the opposite.
  - *The architecture test is narrower than the claim.* `DependencyRuleTests` enforces only that the domain stays pure. Nothing enforces slice or module boundaries. For example, `Documents` calls `Claims.ClaimCommand` and `Handlers` calls `Claims.ClaimCommand`, which is fine, but it means "modules" is a naming convention, not a rule.
- **Approach:** Make the notifications seam real (cheap), and describe the rest accurately.
- **Implementation mapping:**
  - Add `Reference` and `ClaimantId` to the notifiable events (`ClaimAssigned`, `InformationRequested`, `InformationProvided`, `ClaimSettled`, `ClaimRejected`; some already carry `ClaimantId`). Then delete the `db.Claims` query from `NotificationHandler`. The handler then depends only on the event payload and its own table, so the doc sentence becomes true.
  - Fix the diagram to `EP --> INF`, `EP --> DOM`, `INF --> DOM`. Reword: "The domain is the inner ring and is test-enforced. Slices and infrastructure share a project and a DbContext by design (ADR 10)."
  - Frame the system honestly in the walkthrough: one bounded context (Claims), with **Notifications** and **Reporting/MI** as downstream consumers and read models in the same process, plus **Documents** as a supporting capability. Real modules would get their own `DbContext` and schema per module, plus an architecture test (NetArchTest or ArchUnitNET) that forbids `Notifications` from referencing `ClaimsDbContext.Claims`.
- **Flow:** A panellist asks "show me notifications only depends on events" and opens the handler. Today it reads `db.Claims`. After the fix, the handler's only inputs are the envelope and its own table.

### M5. Claim reference is 32 bits with no unique index. Severity: 🟠 Major. [Fix before submission: unique index (S); walkthrough: reference scheme]
**Where:** `Claims.Domain/Claim.cs:58` (`"CLM-" + id.ToString("N")[..8]`); `ClaimsDbContext.cs:163-176` has no index on `Reference`.
**Principle:** domain identity; data integrity.

- **Problem:** Eight hex characters are 32 bits. By the birthday bound, the chance of at least one collision is about 1% at 10,000 claims, about 25% at 50,000, and about 50% at 77,000. A regional insurer covering six markets reaches that within a year or two. Nothing rejects a duplicate, so two customers can end up with the same reference in letters, phone calls and notifications ("Your claim CLM-1A2B3C4D…"). In insurance, a claim reference is a legal and customer-facing identifier.
- **Approach:** Enforce uniqueness now. Later, generate references from a sequence.
- **Implementation mapping:**
  - Now: `b.HasIndex(c => c.Reference).IsUnique();`. A collision then fails loudly as a 500, which is better than silent duplicates. Optionally regenerate and retry once on that specific constraint.
  - Later: a per-market, per-year sequence, for example `UK-2026-000123`, from a database sequence (Postgres) or a `ClaimNumbers` table. This is human-friendly, sortable and guaranteed unique.

### M6. Six markets, one currency: money is a primitive. Severity: 🟠 Major for the panel. [Walkthrough / future (M-L); the assumption is declared]
**Where:** `Claims.Domain/Money.cs`; `Claims.Domain/Events.cs:57-63` (`Gbp.Format`); `Reporting/LiabilityQueries.cs` (`ReportingCurrency = "GBP"`); DECISIONS Assumption 1 and ADR 2.
**Principle:** DDD value objects; primitive obsession.

- **Problem:** `IE, FR, DE, ES, NL` are euro markets. The model stores bare `long` amounts with an implied currency, and the domain even formats event summaries as pounds. Assumption 1 says FX is out of scope, which is a fair time-box call, but "management wants outstanding liability across six markets" is the headline MI requirement. A panel will ask: "a French claimant claims €12,000; what does your liability report show?" Today the answer is £12,000.
- **Approach:** Have an answer ready, and show the seam is cheap.
  - A `Money(long Minor, Currency Currency)` value object in the domain, with arithmetic that refuses to mix currencies.
  - `Market → Currency` as domain data. Claims, reserve and settlement amounts are stored in the policy or market currency.
  - Reporting converts to a reporting currency using an **FX rate snapshot as of the report date**, stored with the report so it is reproducible. Show breakdowns in local currency as well.
  - Remove presentation formatting from the domain: event `Summary` strings with "£" belong in the read model or the frontend, not in `Claims.Domain`.
- **Walkthrough line:** "Amounts are in minor units, so the column type survives multi-currency. What changes is a currency column per amount and an FX snapshot in reporting; the aggregate's invariants do not change."

### M7. Service Bus failure semantics: immediate abandon, no backoff, no DLQ handling. Severity: 🟠 Major. [Walkthrough / future (M)]
**Where:** `Infrastructure/Messaging/ServiceBusConsumerService.cs:59-76`; `servicebus-emulator/Config.json` (`MaxDeliveryCount: 10`, `LockDuration: PT1M`, duplicate detection window `PT10M`).
**Principle:** messaging failure modes.

- **Problem:**
  - Any handler failure is abandoned immediately, and the broker redelivers within milliseconds. A transient database outage of about 2 seconds therefore burns all 10 deliveries and dead-letters perfectly good messages.
  - Sessions make this worse. With `MaxConcurrentCallsPerSession = 1`, a failing message blocks its claim's session through all 10 tries. After it is dead-lettered, later events in that session (for example `InformationProvided` after a dead-lettered `InformationRequested`) are processed without their predecessor.
  - There is no dead-letter consumer, replay tool or alert.
  - Duplicate detection covers only 10 minutes. If the outbox is stuck longer than that (M3), a re-send gets past dedup. The idempotent consumers absorb it, which is the right defence in depth, so say so.
  - The concurrency retry in `EventDispatcher` runs inside the message lock. That is fine at three attempts, but it is worth knowing.
- **Approach:** Add backoff and classify errors.
  - For transient failures, either `DeferMessageAsync` or, more simply with sessions, complete the message and schedule a copy (`ScheduledEnqueueTime` = now + 2^n seconds). Alternatively, use the processor's lock-renewal plus an in-handler Polly retry for database transients.
  - Dead-letter immediately on non-transient errors (deserialization failures, unknown claim) with a reason (`DeadLetterMessageAsync(reason, description)`).
  - Add a dead-letter monitor and replay runbook, and alert on dead-letter count.
- **Note:** `EventDispatcher.cs:22, 68` detects the PK race through `SqliteException` code 1555. That is coupled to the provider. On the move to Postgres it becomes `PostgresException { SqlState: "23505" }`. Put that in the "Postgres migration" checklist, alongside `DateTimeOffsetToBinaryConverter`, which should become `timestamptz`.

### m1. Unused usings and an unused parameter. Severity: 🟡 Minor. [Fix before submission (S, 5 minutes)]
**Where (IDE0005 / IDE0060, verified by build):**
- `Claims/ClaimantEndpoints.cs:4`, `Claims/OfficerEndpoints.cs:4` (`Microsoft.EntityFrameworkCore`)
- `Documents/DocumentEndpoints.cs:6`
- `Infrastructure/OpenApi/OpenApiSetup.cs:2`
- `tests/.../Api/AuthTests.cs:2, 7`
- `Claims.Domain/Claim.cs:156`: `RecordDocument(Guid uploadedBy, …)` never uses `uploadedBy`.

**Recommendation:** Delete the usings. Either put `uploadedBy` into `DocumentUploaded`, which is more useful for audit (who added evidence), or drop the parameter. Consider adding `<EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>` and an `.editorconfig` with `IDE0005 = warning`, so CI keeps this clean.

### m2. Outbox and timeline order by wall-clock `OccurredAt`, and retries reuse a stale `now`. Severity: 🟡 Minor today, latent 🟠. [Fix the `now` capture before submission (S); the sequence column is future]
**Where:** `Claims/OfficerEndpoints.cs:59`, `Claims/ClaimantEndpoints.cs:43`, `Documents/DocumentEndpoints.cs:38` (`now` is captured once, outside `ClaimCommand.ExecuteAsync`); `OutboxDispatcherService.cs:24-25` (`OrderBy(OccurredAt).ThenBy(Id)` with a random v4 `Guid`); `API.md:98` ("ordered per claim (outbox oldest-first with an id tiebreaker)").
**Principle:** event ordering correctness.

- **Problem:** Suppose an officer's `PickUp` takes `now = t1`, loses the race to triage (saved at `t2 > t1`), and retries. The retry reuses `t1`. The outcomes:
  - `ClaimAssigned.OccurredAt < ClaimTriaged.OccurredAt`, although it committed later.
  - `UpdatedAt` moves backwards.
  - If both rows are still unpublished, the relay publishes them in the wrong causal order.

  No consumer is affected today, because `ClaimTriaged` has none. But `API.md` names `ClaimTriaged` "the natural feed for reporting". A reserve projection could then apply a `ReserveAdjusted` before a `ClaimTriaged` that carries an older reserve. The `Id` tiebreaker is random, not causal.
- **Fix:**
  - Read `time.GetUtcNow()` inside the `apply` lambda, so each attempt gets a fresh `now`.
  - Long term, order the outbox by an insertion sequence (`INTEGER` autoincrement, or a Postgres `bigserial`) rather than by domain time. Per-claim order then equals commit order. Optionally add a per-claim `Version` to the envelope, so consumers can detect gaps.

### m3. Doc drift. Severity: 🟡 Minor. [Fix before submission (S)]
- `ARCHITECTURE.md` ER diagram, `INFORMATION_REQUEST` (around lines 177-185): `CancelledAt` is missing. It was added in `ed53a42`.
- `ARCHITECTURE.md:61, 65`: the arrow direction and "dependencies point inward" (see M4).
- `API.md:98`: the "id tiebreaker" ordering claim (see m2).
- `WALKTHROUGH.md:76`: "keeps per-claim order" leaves out the global stall (see M3).
- `WALKTHROUGH.md` "in-memory transport … where the idempotent retry covers the common case": after M1 this becomes much stronger. Before M1, be careful, because the in-memory transport does not retry anything except concurrency conflicts.

### m4. Error contract: hand-rolled ProblemDetails with no field errors or trace id. Severity: 🟡 Minor. [Walkthrough / future (S)]
**Where:** `Errors/DomainExceptionHandler.cs:24-26`.
The handler writes `ProblemDetails` directly, which bypasses `AddProblemDetails()` and `IProblemDetailsService`. As a result:
- There is no `traceId`, `instance` or `type` URI, so support cannot correlate a 409 with logs.
- Validation failures arrive as one `title` string rather than an `errors` dictionary, so the SPA cannot highlight a field.

Use `IProblemDetailsService.TryWriteAsync` with an `HttpValidationProblemDetails` for validation errors. Using exceptions for domain refusals is acceptable here, and it is consistent and documented. Say in the walkthrough that you would move to `Result`/`ErrorOr` if refusal paths became hot or multi-error.

### m5. API idempotency and stale-intent concurrency. Severity: 🟡 Minor. [Walkthrough / future]
- `POST /api/claims` (`ClaimantEndpoints.cs:12-20`) has no `Idempotency-Key`. A double-submit or a client retry after a timeout creates two claims and doubles the liability. For a claimant-facing submit on mobile networks this matters. The fix is a header stored with a unique index on `(ClaimantId, Key)`.
- The server's concurrency token protects only the server's own read-modify-write. A human acting on a stale screen is never detected, because there is no `ETag`/`If-Match`. The single retry in `ClaimCommand` is correct for the triage race, but it means "the state changed under you" never reaches the officer unless the domain refuses the action. For settle and reject, sending `version` in the body and returning 409 on mismatch is cheap and defensible.
- `POST /{id}/information-requests` returns `201` with `Location: /api/claims/{id}` (`OfficerEndpoints.cs:30`). The Location should identify the created request, or the endpoint should return 200. This is a nit.

### m6. Small EF and domain nits. Severity: 🟡 Minor. [Future]
- `ClaimsDbContext.cs:146` exposes `DbSet<InformationRequest>`, which lets code bypass the aggregate. Remove it, because the navigation is enough.
- `TriageHandler.cs:17` uses `Include(c => c.InformationRequests)`, which it does not need.
- Neither `ProcessedMessages` nor `Outbox` is ever pruned. Add a retention job, for example deleting published rows after 7 days and markers after the dedup horizon.
- The liability summary runs 5 queries outside a snapshot transaction, so totals and breakdowns can disagree by one claim under write load. Fine for now. A read model removes it later.
- The reserve is released on close (`Claim.cs:173`) without a `ReserveAdjusted`/`ReserveReleased` event. An actuarial movement report ("reserve movements this month") cannot be rebuilt from events. Emit the release.
- `TriageSweep` shares one `DbContext` for every claim and clears the tracker only on error. Clear it per claim, or delete the sweep (M1).
- Event type is `type.Name` with no schema version. Renaming a record breaks messages already in flight. Add `EventType` constants and a `SchemaVersion` to the envelope before a second consumer team exists.

---

## Topic-by-topic assessment (for the walkthrough)

**Modular monolith and "Clean Architecture lite".** The lite approach holds up for this size, and ADR 10 defends it well. Repositories over `DbSet` would only forward calls, and a handler layer would add ceremony without adding reuse. What it does not have is enforced module boundaries: one `DbContext`, one schema, and slices that read each other's tables. Call it a **feature-sliced monolith with a pure domain core**, then name the steps to real modules:
1. Fat events, so notifications stop reading claims (M4).
2. A `DbContext` and schema per module (Claims, Notifications, Reporting).
3. Architecture tests for module references.
4. `Claims.Application` plus a worker host when consumers leave the API (the ADR 10 trigger).

**DDD and the aggregate.** The aggregate is well bounded: the claim with its information requests, while documents, timeline and notifications are separate records, which is correct. Invariants live inside the aggregate, and every mutation bumps `Version`. Gaps:
- The 0 sentinel (M2).
- Money as a primitive (M6).
- Presentation strings in domain events.
- Authorization semantics (`NotFoundException` for the wrong claimant) inside `ProvideInformation`. That one is defensible as belt-and-braces, but be ready to say why the domain knows about "existence leaks".

**Consistency and concurrency.**
- The outbox: correct.
- Optimistic concurrency: correct, at aggregate level.
- Retry once on commands: correct, minus the stale `now` (m2).
- Bounded handler retry: correct.
- Idempotency markers in the same transaction: correct, and the best part of the design.

The weak link is the in-memory transport's acknowledgement (M1).

**Messaging.** The design is sound. Sessions = per-claim order, subscriptions = independent consumers, `MessageId` = outbox id for dedup. The failure modes to own in the walkthrough:
- Global head-of-line blocking (M3).
- No backoff before dead-lettering (M7).
- A single relay with no leasing (ADR 11 is honest about it).
- Dead-lettering inside a session breaks ordering.
- Service Bus was never run end to end.

On Service Bus versus Kafka: the argument (built-in retry, DLQ, sessions, dedup; no replay needed) is good. Add one sentence: "the outbox table is our replay source if we ever need to rebuild a projection".

**EF Core usage.** Good: `AsNoTracking` on reads, projections in reporting, aggregation pushed into SQL with `GroupBy(_ => 1)`, owned types for the motor and property details, and field-backed navigation. Provider portability items for the move to Postgres:
- `DateTimeOffsetToBinaryConverter` becomes `timestamptz`.
- The SQLite PK error code becomes a Postgres SqlState.
- `EnsureCreated` becomes migrations.
- Random v4 `Guid` keys become `Guid.CreateVersion7()`, which gives index locality.

**DI and composition.** Lifetimes are correct: singleton handlers and dispatcher with scope-per-dispatch, a scoped `CurrentUser`, and a singleton `ServiceBusClient`, sender and storage. `Program.cs` reads cleanly. At 134 lines it would benefit from `AddClaimsMessaging(config)` / `AddClaimsAuth(config)` extension methods. That is a readability gain, not a defect. Startup work (`EnsureCreated`, seed, sweep) runs inline before `app.Run`. That is fine with one instance, but with several instances it should become a migration job or an `IHostedService` behind a distributed lock.

**API design.** Task-based endpoints (`/pickup`, `/settle`, `/reject`) suit a workflow UI better than PATCH-the-status, so defend that choice. The paged queue, string enums, decimal money and generated contract are all good. Gaps: idempotency keys, `If-Match`, and field-level errors (m4, m5).

**Multi-market and scalability: what breaks first.**
1. **SQLite's single writer.** Under concurrent officers, the triage handler and the relay all contend for the write lock. This is the first wall. Fix: Postgres.
2. **The single outbox relay and global head-of-line blocking** (M3). Fix: per-claim blocking, leasing with `FOR UPDATE SKIP LOCKED`, and a sequence column.
3. **Consumers running in the API process.** A notification spike competes with HTTP threads. Fix: a worker host, which is the ADR 10 trigger.
4. **Reporting scanning `Claims`.** Fine to around 10⁶ rows with indexes. After that, a liability and workload read model fed by `ClaimTriaged`/`ReserveAdjusted`/close events. Fix m2's ordering first, or that projection will be wrong.
5. **Market dimension.** Officers can currently see and pick up any market's claims. Real requirements bring market-scoped authorization, team-lead roles and probably **data residency** (UK versus EU under UK GDPR and EU GDPR). That may force a store per region and a cross-region MI feed, which is the strongest argument for keeping reporting as an event-fed read model.

**Testability.** This is excellent for a time-boxed submission: 99 tests in about 10 s, domain unit tests, `WebApplicationFactory` with a fake clock, deterministic interleaving, contract tests and an architecture test. Gaps worth naming:
- Nothing covers the outbox publish-failure path (`Attempts`, batch stop).
- The dispatcher's PK-race branch is untested.
- No test asserts the reserve-0 scenario. Add one, red today, with the M2 fix.
- The architecture test does not cover slices.
- No Service Bus integration test (a given constraint).

---

## Recommended next steps

### Fix before submission (all S; roughly 1-2 h total)
1. **M2 sentinel:** add an explicit "reserve set by officer" flag, or set the default reserve at submit, plus a domain test for the scenario. About 20-30 min.
2. **M4:** add `Reference` and `ClaimantId` to the notifiable events, remove the `db.Claims` read from `NotificationHandler`, and fix the layer diagram and the "only coupling" wording. About 30 min.
3. **M5:** add a unique index on `Claim.Reference`. About 5 min. Mention the sequence scheme in the walkthrough.
4. **m1:** remove the unused usings, and use `uploadedBy` in `DocumentUploaded` or drop it. About 5 min.
5. **m2 (partial):** take `now` inside the `ClaimCommand` apply lambda. About 10 min.
6. **m3:** fix doc drift (`CancelledAt` in the ER diagram, the ordering claims, the walkthrough line 76). About 10 min.
7. **M1, if there is time left in the cap:** make in-memory publish synchronous and delete or gate `TriageSweep`. About 30-45 min including test adjustments. If you skip it, open the walkthrough's messaging section with it as "the first thing I'd change".

### Walkthrough / future work (in the order I would raise them)
1. M1, if not done: the in-memory transport's at-most-once acknowledgement and why the sweep exists. (S)
2. M6: the currency model and FX snapshot for six-market liability. (M-L)
3. M3: per-claim rather than global outbox blocking, poison-row parking, a sequence ordering column and lag metrics. (M)
4. M7: Service Bus backoff, dead-letter classification and monitoring, and the end-to-end emulator test. (M)
5. The scalability path: Postgres and migrations, a worker host with `Claims.Application`, and an event-fed MI read model. (L)
6. m5: idempotency keys on submit and `If-Match` on decisions. (S-M)
7. Market-scoped authorization, a manager role and data residency. (M-L)

---

## Open questions
- Is "reserve = claimed amount" meant as the product's default, or as a placeholder for a real case-reserving policy? The answer changes whether the reserve belongs to triage at all (M2).
- Do the six markets share a single legal entity and data region? If UK and EU data must be separated, the "single consistent data model" argument for the monolith needs a regional caveat.
- What is the expected peak claim volume, for example after a storm event in one market? That determines when SQLite's single writer and the global outbox stall (M3) become visible.
- Should management see liability in local currency, in reporting currency, or both, and as of which FX date?
