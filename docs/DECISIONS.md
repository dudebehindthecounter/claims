# Decisions

## Architecture

- **Modular monolith** with a transactional outbox, SQLite storage and a pluggable `IMessageTransport` (InMemory by default, Azure Service Bus optional).
- **Where a rule lives (the boundary test).** If a product owner could change a refusal, a default, a choice or an order of steps, it is a business decision. It belongs in `Claims.Domain` as a method on `Claim` or in `TriagePolicy`, and it throws `ClaimValidationException` or `InvalidClaimTransitionException`. Persistence only protects stored data: concurrency tokens, required columns, keys, and `DbUpdateException`/`DbUpdateConcurrencyException`. Persistence must never hold a business refusal. Endpoints only orchestrate: they load, authorize ownership, call one domain method, save and map the result. There is deliberately no command/handler (CQRS) layer, because the time box rules it out and nothing is shared between operations that would need one.
- **Clean Architecture, lite.** Dependencies point inward: `Infrastructure/` -> feature slices -> `Claims.Domain`, and the domain depends on nothing. This is enforced by `DependencyRuleTests`. Feature slices use `ClaimsDbContext` directly as the unit of work and for read queries (no repositories). Code that talks to the outside world (EF configuration, Service Bus, file storage) lives under `Claims.Api/Infrastructure/`. No Application or Infrastructure projects until a second host process needs the same use cases (for example, moving the Service Bus consumers into a separate worker).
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

    The trade-off: no long-retention replay, and the code is tied to the broker. This is contained behind `IMessageTransport`, so a Kafka transport is a single new class.

