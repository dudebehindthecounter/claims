# Technical walkthrough: talk track

For the 30 to 60 minute session. Follows the challenge's format: presentation and demo (15-20 min), technical discussion (10-15 min), future improvements (10 min), open discussion (5 min). Times are targets.

## Before the session

- API: `dotnet run --project backend/src/Claims.Api`. Frontend: `cd frontend; npx ng serve`. Open http://localhost:4200. Have `http://localhost:5080/scalar/v1` and `docs/ARCHITECTURE.md` open in other tabs.
- Delete `backend/src/Claims.Api/App_Data` first for a clean seed (4 users, 12 sample claims).
- Two browser profiles (or one normal and one private window): claimant Alice in one, officer Olivia in the other.

## 1. Solution presentation (15-20 min)

### 1a. Framing and priorities (2 min)

- The brief is deliberately open, so I recorded 13 assumptions up front (`DECISIONS.md`): six markets, GBP only, two roles, lifecycle, 14-day SLA, reserve as the liability measure.
- Priority order: backend first (domain, API, events), then the frontend. P0 backend core, P1 events and contract, P2 the Angular UI, P0-docs documentation. What I cut: reassignment, manager role, FX, real IdP, push updates.

### 1b. Architecture (5 min), `ARCHITECTURE.md`

- Answer the design questions explicitly:
  - **Domain modelling:** `Claim` aggregate with information requests; documents, timeline and notifications are separate records; the ER diagram.
  - **Service architecture:** modular monolith. Reasons: one small team, a 2-3 h box, one consistent data model that liability reporting needs. The split seams: feature folders, `IMessageTransport`, and event-carried state: the notifiable events carry the reference and the recipient, so the notification handler builds messages from the payload alone and never reads the claims table. First extraction candidate: notifications (it would still need its own `DbContext` and schema). Triage does load the `Claim` aggregate, correctly, because it mutates it: it is claims behaviour run asynchronously, not a separate module. Honest name: a feature-sliced monolith with a pure domain core; slice boundaries are a folder convention, only the domain rule is test-enforced.
  - **Communication:** synchronous REST for commands and queries that need an immediate answer; asynchronous events for triage and notifications, and future payments, fraud scoring and BI. Show the table.
  - **Async processing:** show the sequence diagram. Outbox to avoid dual writes; at-least-once delivery; idempotent consumers; the UI shows "Assessing" and polls.
- State machine diagram: rules live in `Claim.cs`. The boundary test: if a product owner could change it, it is a domain rule.
- Layer view: Clean Architecture, lite, enforced by a test. Why no CQRS handlers.
- Service Bus instead of Kafka: a deliberate deviation from the brief, I will say so up front. Sessions, subscriptions, dead-lettering and duplicate detection, against no replay. Contained behind `IMessageTransport`. ARCHITECTURE section 6 maps each Kafka concept onto Service Bus. Be honest that it was not run end to end: the emulator-backed dead-letter test exists but has only been skipped (no Docker on the dev machine).

### 1c. Live demo (10 min), the end-to-end flow

1. **Login as Alice** (claimant). Show the seeded claims list and a detail page with the timeline.
2. **Submit a motor claim**: claimed amount 12,000 (or 500 with a third party). Show the validation (3 decimals, future date). On submit, the detail shows **Assessing**; within a couple of seconds it flips to **High** priority (>= £10,000 or motor with third party) and the timeline shows "Claim assessed". The reserve (set to the claimed amount) is internal: Alice never sees it, Olivia will. Mention: this was an event, not part of the request.
3. **Switch to Olivia** (officer). The queue is ordered High first, then oldest. Show the filters. Open Alice's new claim and **pick it up**; note the Age column and the reserve on the officer view. Over-SLA (older than 14 days) is shown as counts on the **dashboard** (my workload and team workload), not in the queue.
4. Back as Alice: the bell shows "Your claim ... is being reviewed" (notifications poll every 15 s; click the bell to mark read).
5. As Olivia: **request information** ("Please send photos"). Alice sees the request on the claim and the notification; she **responds** and **uploads** a PDF or image (try a `.txt` file: server rejects it with a clear message). The claim returns to Under review; Olivia is notified.
6. As Olivia: **adjust the reserve**, then **settle** (try an amount above the claimed amount: refused with a 400) or **reject** with a reason. Show the claimant's notification and the closed claim.
7. **Dashboard**: my workload (open, over SLA, closed in 30 days, average days to close), team workload (unassigned, per officer) and **liability** (outstanding reserve by market, type, status; settled in the last 30 days). Show that the settled claim's reserve drops out of outstanding liability.
8. Scalar UI (`/scalar/v1`) briefly: the contract the frontend types are generated from.

If something fails live: the claim detail and queue are authoritative, a 409 shows the server's reason and re-reads the claim.

## 2. Technical discussion (10-15 min): trade-offs to be ready for

- **Service Bus vs Kafka.** Why, and what I give up (replay, throughput). How to swap back (ADR 7). Sessions vs partitions, subscriptions vs consumer groups.
- **Outbox.** What it protects against, what it costs (a poller, at-least-once, latency up to the poll interval), the single-poller limitation (ADR 11).
- **Concurrency.** Triage and user commands race on `Claim.Version`. The first review found triage losing the race was dropped for good; the fix is a dispatcher retry and a single command retry. Show the deterministic interleaving tests.
- **Money as minor units.** Why, and the OpenAPI decimal problem and its fix.
- **Rules in the domain.** Show `Claim.Settle` and its tests; an endpoint is a few lines around one call. What I traded away (endpoints know about EF).
- **In-memory transport semantics.** It acknowledges on enqueue, so a handler failure other than a concurrency conflict (the dispatcher retries those up to 3 times) drops the message: triage is recovered by the startup sweep, a lost notification is not. Acceptable as a dev default; the first thing I would change is a synchronous in-memory publish, but only together with per-claim blocking and parking, because with today's global-order relay a persistently failing handler would block every event.
- **404 instead of 403.** The leak argument.
- **Polling.** Cost, bounds (3 s, 20 polls, timeouts) and the push upgrade.
- **Testing strategy.** Domain unit tests, API tests through `WebApplicationFactory` with a fake clock, an architecture test, contract tests on the OpenAPI document, 27 frontend tests with fake timers. What is not covered: Service Bus end to end, a full browser click-through.
- **How AI was used.** Subagent-driven: a fresh implementer and an independent reviewer per task. Examples of what review caught and what I overrode (the journal's "Overrides" section).

## 3. Future improvements (10 min)

In rough priority order.

1. **Verify and test the Service Bus path**: run `ServiceBusDeadLetterTests` (Testcontainers) on a machine with Docker, which also validates the emulator `Config.json`; run it in CI with `CLAIMS_REQUIRE_DOCKER=1`; add a session-ordering test; run end to end. Add backoff for transient handler failures (today a failure is abandoned and redelivered at once, so a short database outage can burn all 10 deliveries), dead-letter non-transient errors immediately with a reason, and monitor and alert on the dead-letter queue with a replay runbook.
2. **Real identity provider** (Entra ID / OIDC), roles from claims, remove the demo login.
3. **Postgres and EF migrations** instead of SQLite and `EnsureCreated`.
4. **Push instead of polling**: SSE or SignalR fed by the same event handlers.
5. **Reassignment and a manager role**, with a team lead view and permissions; workload balancing suggestions.
6. **FX and multi-currency**: a `Money(minor, currency)` value object and a currency per amount (five of the six markets are EUR), a rates source, and reporting-currency conversion with an FX rate snapshot as of the report date, stored with the report. Move the "£" summary formatting out of the domain events.
7. **Managed identity** for Service Bus instead of connection strings; the JWT signing key (already out of committed config, ADR 15) read from Key Vault.
8. **Split notifications out** along the existing event seam, then triage; introduce `Claims.Application` and `Claims.Infrastructure` projects when a second host needs the use cases (ADR 10).
9. **Documents:** blob storage, virus scanning, retention, signed download URLs.
10. **Outbox hardening:** per-claim blocking instead of the global stop (a failing row should hold back only its own claim), parking of poison rows after N attempts, an insertion-sequence column for causal ordering, row leasing for multiple relays, metrics and alerts on outbox lag and dead-letter counts. Then make in-memory publish synchronous together with per-claim blocking and parking of failing rows; then the startup sweep can go.
11. Paging and cancellation on the officer queue, claim references from a per-market, per-year sequence (for example `UK-2026-000123`) instead of 12 hex characters of the id, an SLA breach alert, audit log export, freshness check for `openapi.json` in CI.

## 4. Open discussion (5 min)

Likely questions and where the answers are:

- "Why not microservices?" `ARCHITECTURE.md` section 6.
- "What happens if the broker is down?" Commands still succeed (outbox); events publish when it returns; the relay retries and keeps per-claim order. Be precise: it publishes in global order and a stuck row currently blocks all claims, not only its own (ADR 11); per-claim blocking and parking are future work.
- "What if a message is processed twice?" `ProcessedMessage` marker (ADR 8).
- "How do you know the liability number is right?" Reserve is an explicit field, summed in SQL over `*Minor` columns, with tests to the penny, and closing a claim releases its reserve.
- "What would you do differently?" Run a browser pass earlier: the first rendered UI check found USD formatting and layout bugs that unit tests could not.
