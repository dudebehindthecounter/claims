# Claims Management Platform Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build a claims platform where claimants submit and track motor/property claims, and claims officers pick up, assess, request info on, and settle or reject them. Officers also get workload and liability dashboards. The backend is .NET, the frontend is one Angular app with role-based areas, and side effects run through Azure Service Bus.

**Architecture:** A **modular monolith**: one ASP.NET Core API, with feature folders and a pure `Claims.Domain` library that holds the claim state machine. It follows a lite form of Clean Architecture: a test enforces the inward dependency rule, and the adapters to the outside world live under `Infrastructure/`. There are no extra layer projects. User-initiated commands and queries are synchronous REST. Domain events go into a **transactional outbox** in the same SQLite transaction as the state change. A background dispatcher then publishes them to an Azure Service Bus topic, with one session per claim for ordering and one subscription per consumer. Idempotent in-process consumers handle async triage and notifications. The transport can be switched (`InMemory` | `ServiceBus`), so the app and tests run without Docker or Azure. The real Service Bus path is the same code behind one interface. The Angular app uses lazy-loaded `claimant/` and `officer/` areas behind role guards. It uses TypeScript types generated from the API's OpenAPI document.

**Tech Stack:** .NET 10 (LTS, pinned by `global.json`), ASP.NET Core minimal APIs, EF Core 10 + SQLite, JWT bearer auth, Azure.Messaging.ServiceBus 7.x, Microsoft.AspNetCore.OpenApi + Scalar UI, xUnit + Microsoft.AspNetCore.Mvc.Testing. For the frontend: Angular 21 (standalone + signals), Angular Material, openapi-typescript, Vitest (Angular default). Docker Compose runs the Azure Service Bus emulator (with Azure SQL Edge) for local end-to-end runs.

**Spec:** `C:\Users\Brendon.Lim\OneDrive - Access UK Ltd\Documents\Dev Challenge.docx` (the challenge) and `...\Documents\Brief.docx` (the submission format). The brief is deliberately underspecified. The assumptions this plan relies on are listed below, and Task 1 records them in `docs/DECISIONS.md`.

## Assumptions (recorded verbatim into `docs/DECISIONS.md` in Task 1)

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

## Global Constraints

- Backend target `net10.0`. `global.json` pins SDK `10.0.404` with `"rollForward": "latestFeature"` (the machine's default SDK is 11).
- Node `v20.19.5` is installed. Use `@angular/cli@21`.
- **Docker is not installed on the dev machine.** Default transport is `InMemory`, and every automated test uses `InMemory`. The Service Bus path is verified manually (Task 10) against the emulator in Docker, or against a real Standard-tier namespace.
- Money is stored as `long` **minor units (pence)**. Columns are named `*Minor`. The API exposes `decimal` with ≤ 2 dp, and anything with more decimal places is rejected with 400. (Reason: EF Core SQLite cannot `SUM` decimals.)
- `DateTimeOffset` columns use `DateTimeOffsetToBinaryConverter` (configured once in `ConfigureConventions`), so SQLite can compare and order them.
- All enums are serialized as strings (`JsonStringEnumConverter`) in the API.
- Errors are RFC 7807 `ProblemDetails`. Validation errors → 400. Illegal state transition or concurrency conflict → 409. A claim that is not found **or not owned by the calling claimant** → 404 (never 403, so that existence is not leaked).
- Service Bus topic is `claim-events`, with subscriptions `triage` and `notifications`. `MessageId` = `EventId` (for duplicate detection), `SessionId` = `ClaimId` (for per-claim order), `Subject` = `EventType`, and the body is the JSON `EventEnvelope`. A real namespace's connection string is never committed.
- API port is `http://localhost:5080`. Angular runs on `http://localhost:4200` and proxies `/api` → 5080 (so no CORS is needed).
- Seeded users (always): `alice@claimant.demo`, `bob@claimant.demo` (Claimant), `olivia@officer.demo`, `omar@officer.demo` (ClaimsOfficer).
- **Every task ends by appending an entry to `docs/AI-JOURNAL.md`:** prompt given, what was accepted, what was challenged or overridden, and why. Then commit. The journal is an assessed deliverable.
- **Where a rule lives (the boundary test).** If a product owner could change a refusal, a default, a choice or an order of steps, it is a business decision. It belongs in `Claims.Domain` as a method on `Claim` or in `TriagePolicy`, and it throws `ClaimValidationException` or `InvalidClaimTransitionException`. Persistence only protects stored data: concurrency tokens, required columns, keys, and `DbUpdateException`/`DbUpdateConcurrencyException`. Persistence must never hold a business refusal. Endpoints only orchestrate: they load, authorize ownership, call one domain method, save and map the result. There is deliberately no command/handler (CQRS) layer, because the time box rules it out and nothing is shared between operations that would need one. Record this in DECISIONS.
- **Clean Architecture, lite.** Dependencies point inward: `Infrastructure/` → feature slices → `Claims.Domain`, and the domain depends on nothing.
  - `DependencyRuleTests` (Task 2) enforces this. If it fails, the build is broken.
  - Feature slices may use `ClaimsDbContext` directly as the unit of work and for read queries. Do not wrap it in repositories.
  - Code that talks to the outside world (EF configuration, Service Bus, file storage) lives under `Claims.Api/Infrastructure/`, and slices reach it through `IMessageTransport`, `DocumentStorage` and `TimeProvider`.
  - Do not add Application or Infrastructure *projects* until the split trigger is met. The trigger is a second host process that needs the same use cases, for example moving the Service Bus consumers into a separate worker.
- **Evidence rules:**
  - "Failing first" counts only if the test actually ran and failed for the expected reason. A compile error is not that evidence, so note it as "compile-fail only" in the journal.
  - Before reporting a task done, read the actual `dotnet test`/`ng test` output and check the diff, including untracked files. Then record the pass count in the journal.
  - Never claim that something was verified when it was not run (see Task 10 Step 5).
  - Build no generic frameworks, wrapper services, extra projects or tracking documents beyond the files listed in this plan.
- **Time box:** target 2–3 h, hard cap 5 h. Priority tiers: **P0** = Tasks 1–8 (backend core), **P1** = Tasks 9–11 (events, Service Bus, contract), **P2** = Tasks 12–14 (frontend), **P0-docs** = Task 15. Task 15 must happen even if P2 is cut, so leave about 30 min for it.

## Review Focus

1. **Two officers pick up the same claim at the same moment.** Exactly one succeeds and the other gets 409. The `Version` concurrency token must work. This is pinned by a test in Task 3 (token) and in Task 6 (API).
2. **A claimant guesses another claimant's claim id.** Detail, respond, upload and download all return 404. Pinned by tests in Tasks 5 and 7.
3. **Service Bus delivers an event twice (at-least-once: lock expiry, abandon/retry, or an outbox re-send outside the duplicate-detection window).** This must produce no duplicate notifications and no double triage. Pinned in Task 9 (the same envelope is dispatched twice → one notification).
4. **Triage arrives after an officer already picked up or closed the claim.** Triage must never change the status or overwrite a reserve the officer has set. Pinned in Task 2 (`ApplyTriage` no-op cases).
5. **Hostile or oversized uploads:** an `../../x.pdf` filename, a `.exe` with a forged extension, or a file > 10 MB. Each must be rejected or stored under a generated name. Pinned in Task 7.

---

## File Structure

```
claims/
  global.json  .gitignore  README.md  docker-compose.yml  servicebus-emulator/Config.json
  docs/
    AI-JOURNAL.md  DECISIONS.md  ARCHITECTURE.md  API.md  openapi.json (generated)
  backend/
    Claims.slnx
    src/Claims.Domain/            # pure: no EF, no ASP.NET
      Enums.cs  Money.cs  Claim.cs  InformationRequest.cs  User.cs
      Events.cs  Exceptions.cs  TriagePolicy.cs
    src/Claims.Api/
      Program.cs  appsettings.json  appsettings.Development.json
      # --- feature slices (use cases: endpoints, DTOs, queries, consumers) ---
      Auth/         AuthEndpoints.cs  TokenService.cs  CurrentUser.cs
      Claims/       ClaimDtos.cs  ClaimantEndpoints.cs  OfficerEndpoints.cs  ClaimQueries.cs
      Documents/    DocumentEndpoints.cs
      Reporting/    ReportingEndpoints.cs  WorkloadQueries.cs  LiabilityQueries.cs
      Notifications/NotificationEndpoints.cs
      Handlers/     TriageHandler.cs  NotificationHandler.cs
      Errors/       DomainExceptionHandler.cs
      # --- adapters to the outside world (EF/SQLite, Service Bus, disk) ---
      Infrastructure/
        Persistence/  ClaimsDbContext.cs  Entities.cs (OutboxMessage, ClaimTimelineEntry, ClaimDocument, Notification, ProcessedMessage)  SeedData.cs
        Messaging/    EventEnvelope.cs  IMessageTransport.cs  IEventHandler.cs  EventDispatcher.cs  OutboxDispatcherService.cs  InMemoryTransport.cs  ServiceBusTransport.cs  ServiceBusConsumerService.cs  ServiceBusMessageMapper.cs  EnvelopeSerializer.cs  ServiceBusOptions.cs
        Documents/    DocumentStorage.cs
    tests/Claims.Tests/
      Architecture/DependencyRuleTests.cs
      Domain/ClaimTests.cs
      Api/ClaimsApiFactory.cs  Api/Eventually.cs  Api/*Tests.cs
  frontend/                       # ng new
    proxy.conf.json
    src/app/core/{auth,api}/  src/app/features/{login,claimant,officer}/  src/app/shared/
```

---

### Task 1: Repository scaffold, health check, decision log (≈15 min, P0)

**Files:**
- Create: `global.json`, `.gitignore` (`dotnet new gitignore` plus `node_modules/`, `App_Data/`, `*.db`), `README.md` (skeleton headings only: Overview, Prerequisites, Run, Test, Docs), `docs/AI-JOURNAL.md`, `docs/DECISIONS.md`
- Create: `backend/Claims.slnx`, `backend/src/Claims.Domain/Claims.Domain.csproj`, `backend/src/Claims.Api/` (`dotnet new web`), `backend/tests/Claims.Tests/` (`dotnet new xunit`, with references to both projects and `Microsoft.AspNetCore.Mvc.Testing`)
- Test: `backend/tests/Claims.Tests/Api/HealthTests.cs`, `Api/ClaimsApiFactory.cs`

**Interfaces:**
- Produces: `public partial class Program;` (in `Program.cs`, so the test factory can see it). Also `ClaimsApiFactory : WebApplicationFactory<Program>`, which sets `Messaging:Transport=InMemory`, `Seed:SampleClaims=false`, a unique SQLite file `claims-test-{Guid}.db` in the temp dir (deleted on dispose), and a unique temp `Documents:StoragePath`. Later tasks add `Task<HttpClient> ClientForAsync(string email)` to it (Task 4).

- [ ] **Step 1:** `git init`, then create the files above. Add `README.md` and `docs/DECISIONS.md` (the Assumptions section of this plan, verbatim, under the heading "Assumptions"). Add `docs/AI-JOURNAL.md` with entry #1 = this planning session: the prompt ("go through the attached docs, then write a plan"), and the key decisions accepted (modular monolith, outbox, SQLite, InMemory transport fallback because Docker is absent, and Azure Service Bus chosen over Kafka at the user's direction). Add entry #2 as a **challenged/overridden** item. We considered applying an in-house CQRS slice playbook. We kept two of its principles: the business-vs-persistence boundary test and the evidence rules. We rejected its command/handler layering and its legacy "responsibility calibration" procedure. The reasons: this is a greenfield build with no legacy code to calibrate, and the layering costs too much for the time box. Describe the playbook only generically, and do not copy its text or internal paths into this repo. Add entry #3 as another **challenged/overridden** item. We considered full Clean Architecture (four projects: Domain, Application, Infrastructure and Api, plus repository and unit-of-work ports). We adopted only its dependency rule, enforced by a test, and an `Infrastructure/` folder. We turned down the extra projects and the repository wrappers for four reasons: they would roughly add 15–25 files to a 2–3 h box, they would bring back the command/handler layer from entry #2, repositories over EF's `DbContext` would just pass calls through, and reporting queries would have to either bypass them or be bent to fit. The decision is to split into projects when a second host process needs the same use cases.
- [ ] **Step 2: Write the failing test.** `HealthTests.Get_health_returns_200` uses `factory.CreateClient().GetAsync("/health")` and asserts `HttpStatusCode.OK`.
- [ ] **Step 3:** Run `dotnet test backend/Claims.slnx`. Expected: FAIL with 404.
- [ ] **Step 4:** In `Program.cs`, add `app.MapGet("/health", () => Results.Ok(new { status = "ok" }))` and set the launch profile URL to `http://localhost:5080`.
- [ ] **Step 5:** Run `dotnet test backend/Claims.slnx`. Expected: 1 passed.
- [ ] **Step 6: Commit.** `git add -A && git commit -m "chore: scaffold solution, health check, decision log and AI journal"`

---

### Task 2: Domain model and claim state machine (≈30 min, P0)

**Files:**
- Create: `backend/src/Claims.Domain/{Enums,Money,Claim,InformationRequest,User,Events,Exceptions,TriagePolicy}.cs`
- Test: `backend/tests/Claims.Tests/Domain/ClaimTests.cs`, `Domain/MoneyTests.cs`, `Architecture/DependencyRuleTests.cs`

**Interfaces (Produces, all in namespace `Claims.Domain`):**
- `enum ClaimType { Motor, Property }`, `enum Market { UK, IE, FR, DE, ES, NL }`, `enum ClaimStatus { Submitted, UnderReview, InformationRequested, Settled, Rejected }`, `enum ClaimPriority { Unassessed, Normal, High }`, `enum UserRole { Claimant, ClaimsOfficer }`, `enum PropertyDamageType { Fire, Flood, Theft, Storm, Other }`
- `record MotorDetails(string VehicleRegistration, bool ThirdPartyInvolved)`, `record PropertyDetails(string PropertyAddress, PropertyDamageType DamageType)`
- `static class Money { long ToMinor(decimal amount); decimal FromMinor(long minor); }`. `ToMinor` throws `ClaimValidationException` if the amount is negative or has more than 2 dp.
- `class User { Guid Id; string Email; string DisplayName; UserRole Role; }`
- `record NewClaim(Guid ClaimantId, ClaimType Type, Market Market, string PolicyNumber, DateOnly IncidentDate, string Description, long ClaimedAmountMinor, MotorDetails? Motor, PropertyDetails? Property)`
- `class Claim` with private setters and these properties: `Id, Reference, ClaimantId, Type, Market, PolicyNumber, IncidentDate, Description, Status, Priority, AssignedOfficerId (Guid?), ClaimedAmountMinor, ReserveAmountMinor, SettledAmountMinor (long?), DecisionNotes (string?), SubmittedAt, UpdatedAt, ClosedAt (DateTimeOffset?), Version (int), Motor, Property, IReadOnlyList<InformationRequest> InformationRequests, IReadOnlyList<IDomainEvent> DomainEvents, bool IsOpen`. Methods:
  - `static Claim Submit(NewClaim input, DateTimeOffset now)`. The reference is `"CLM-" + 8 uppercase hex chars of Id`.
  - `void ApplyTriage(ClaimPriority priority, long initialReserveMinor, DateTimeOffset now)`
  - `void PickUp(Guid officerId, DateTimeOffset now)`
  - `InformationRequest RequestInformation(Guid officerId, string question, DateTimeOffset now)`
  - `void ProvideInformation(Guid claimantId, Guid requestId, string response, DateTimeOffset now)`
  - `void AdjustReserve(Guid officerId, long reserveMinor, DateTimeOffset now)`
  - `void Settle(Guid officerId, long amountMinor, string? notes, DateTimeOffset now)`
  - `void Reject(Guid officerId, string reason, DateTimeOffset now)`
  - `void RecordDocument(Guid uploadedBy, Guid documentId, string fileName, DateTimeOffset now)`
  - `void ClearDomainEvents()`
  - Every mutating method increments `Version`, sets `UpdatedAt`, and appends exactly one event.
- `class InformationRequest { Guid Id; Guid ClaimId; string Question; Guid RequestedBy; DateTimeOffset RequestedAt; string? Response; DateTimeOffset? RespondedAt; bool IsOpen => Response is null; }`
- `interface IDomainEvent { Guid ClaimId { get; } DateTimeOffset OccurredAt { get; } string Summary { get; } }` with records: `ClaimSubmitted(ClaimId, OccurredAt, ClaimantId, Reference)`, `ClaimTriaged(..., Priority, ReserveMinor)`, `ClaimAssigned(..., OfficerId)`, `InformationRequested(..., RequestId, ClaimantId, Question)`, `InformationProvided(..., RequestId, OfficerId)`, `ReserveAdjusted(..., OldMinor, NewMinor)`, `ClaimSettled(..., ClaimantId, AmountMinor)`, `ClaimRejected(..., ClaimantId, Reason)`, `DocumentUploaded(..., DocumentId, FileName)`. `Summary` is a human sentence used for the timeline, e.g. `"Information requested: {Question}"`.
- `class ClaimValidationException : Exception` (→ 400), `class InvalidClaimTransitionException : Exception` (→ 409), `class NotFoundException : Exception` (→ 404)
- `static class TriagePolicy { (ClaimPriority Priority, long ReserveMinor) Assess(Claim claim); }` (Assumption 7; reserve = `ClaimedAmountMinor`)

**Rules the tests pin:**
- **Submit:** the description must not be blank, the incident date must be ≤ the `now` date, the claimed amount must be > 0, and the policy number must not be blank. `Type == Motor` requires `Motor != null && Property == null`, and the opposite applies for Property. A valid submit gives status `Submitted` and priority `Unassessed`, and raises one `ClaimSubmitted`.
- **ApplyTriage:** if `Priority != Unassessed` or `!IsOpen`, it is a **no-op that raises no event** (idempotent and safe if it arrives late). Otherwise it sets the priority. It sets the reserve only when `ReserveAmountMinor == 0` (so it never overwrites an officer's reserve). It **never changes Status**.
- **PickUp:** requires `Status == Submitted && AssignedOfficerId == null`. Afterwards the status is `UnderReview`.
- **RequestInformation / AdjustReserve / Settle / Reject:** require the caller to be `AssignedOfficerId`. Otherwise they throw `InvalidClaimTransitionException`. `RequestInformation` requires `UnderReview` or `InformationRequested`, and sets the status to `InformationRequested`.
- **ProvideInformation:** the caller must be the claimant, and the request must exist and be open (otherwise `NotFoundException`). When no open requests remain, the status goes back to `UnderReview`.
- **Settle:** requires `UnderReview`, and `0 < amount ≤ ClaimedAmountMinor`. It sets `SettledAmountMinor` and `ClosedAt`, and sets `ReserveAmountMinor = 0`.
- **Reject:** requires `UnderReview` or `InformationRequested`, and a reason that is not blank. It sets `DecisionNotes` and `ClosedAt`, and sets the reserve to 0.
- **AdjustReserve:** requires `IsOpen` and a reserve ≥ 0.
- **RecordDocument:** requires `IsOpen`.

- [ ] **Step 1: Write failing tests** in `ClaimTests.cs`. Use a helper `Claim NewMotor(long claimedMinor = 250_000, bool thirdParty = false)` and a fixed `now = 2026-12-10T10:00Z`. Tests:
  - `Submit_valid_motor_claim_is_Submitted_and_Unassessed_with_one_event`
  - `Submit_rejects_future_incident_date`, `Submit_rejects_zero_amount`, `Submit_rejects_motor_without_motor_details` (each `Assert.Throws<ClaimValidationException>`)
  - `Triage_sets_High_for_third_party_and_reserve_equal_to_claimed`, using `TriagePolicy.Assess(NewMotor(250_000, thirdParty: true))` → `(High, 250_000)`, and `Assess(NewMotor(999_999))` → `Normal`, `Assess(NewMotor(1_000_000))` → `High`
  - `ApplyTriage_twice_is_noop_second_time`: the event count stays at 1 after the second call
  - `ApplyTriage_after_pickup_keeps_UnderReview`
  - `ApplyTriage_does_not_overwrite_officer_reserve`: pick up, `AdjustReserve(o, 100_000)`, then `ApplyTriage(Normal, 250_000)` → the reserve stays `100_000`
  - `ApplyTriage_on_closed_claim_is_noop`
  - `PickUp_twice_throws_InvalidClaimTransition`
  - `Settle_by_non_assigned_officer_throws`
  - `Settle_above_claimed_amount_throws_validation`
  - `Settle_sets_reserve_zero_and_closes`
  - `RequestInformation_then_ProvideInformation_returns_to_UnderReview`
  - `ProvideInformation_by_other_claimant_throws`
  - `Reject_requires_reason`
  - `Every_mutation_increments_Version`
  - In `MoneyTests`: `ToMinor(12.34m) == 1234`, `ToMinor(12.345m)` throws, `ToMinor(-1m)` throws, `FromMinor(1234) == 12.34m`
  - In `DependencyRuleTests` (plain reflection, no extra package):
    - `Domain_has_no_dependency_on_infrastructure_or_api`: `typeof(Claim).Assembly.GetReferencedAssemblies()` contains no name starting with `Microsoft.EntityFrameworkCore`, `Microsoft.AspNetCore`, `Azure` or `Claims.Api`.
    - `Domain_types_do_not_use_infrastructure_namespaces`: no public or non-public type in `Claims.Domain` has a field, property, constructor parameter or method parameter whose type namespace starts with `Microsoft.EntityFrameworkCore`, `Microsoft.AspNetCore`, `Azure` or `Claims.Api`.
    - Before Step 3, check that the test can fail. Temporarily add `<PackageReference Include="Microsoft.EntityFrameworkCore" />` to `Claims.Domain.csproj` together with one `DbSet<Claim>` field, and run the test. Expected: FAIL. Then revert. Record in the journal that the test was observed failing.
- [ ] **Step 2:** Run `dotnet test backend/Claims.slnx --filter "FullyQualifiedName~Domain|FullyQualifiedName~Architecture"`. Expected: compile failure / FAIL for the domain tests. The dependency-rule tests pass once the project compiles, because their failing run is the deliberate check above.
- [ ] **Step 3:** Implement the domain types listed in Interfaces. `Claim` needs a private parameterless constructor for EF, and the collections need private backing fields (`_informationRequests`, `_domainEvents`).
- [ ] **Step 4:** Run the same filter. Expected: all pass.
- [ ] **Step 5:** Add a journal entry, then commit: `git commit -m "feat(domain): claim aggregate, state machine, triage policy"`

---

### Task 3: Persistence, outbox, timeline, concurrency, seeding (≈25 min, P0)

**Files:**
- Create: `backend/src/Claims.Api/Infrastructure/Persistence/{ClaimsDbContext,Entities,SeedData}.cs`
- Modify: `Program.cs` (register `AddDbContext<ClaimsDbContext>(UseSqlite(conn))`, `EnsureCreated()` and seed at startup), `appsettings.json` (`ConnectionStrings:Claims = "Data Source=App_Data/claims.db"`, `Seed:SampleClaims = true`)
- Test: `backend/tests/Claims.Tests/Api/PersistenceTests.cs`

**Interfaces:**
- Consumes: the Task 2 domain types.
- Produces (namespace `Claims.Api.Infrastructure.Persistence`):
  - `class OutboxMessage { Guid Id; Guid ClaimId; string EventType; string Payload; DateTimeOffset OccurredAt; DateTimeOffset? PublishedAt; int Attempts; }`
  - `class ClaimTimelineEntry { Guid Id; Guid ClaimId; string EventType; string Summary; DateTimeOffset OccurredAt; }`
  - `class ClaimDocument { Guid Id; Guid ClaimId; string FileName; string ContentType; long SizeBytes; string StorageKey; Guid UploadedBy; DateTimeOffset UploadedAt; }`
  - `class Notification { Guid Id; Guid UserId; Guid ClaimId; string Message; DateTimeOffset CreatedAt; DateTimeOffset? ReadAt; }`
  - `class ProcessedMessage { Guid EventId; string Handler; DateTimeOffset ProcessedAt; }` (composite PK `(EventId, Handler)`)
  - `ClaimsDbContext` with `DbSet`s `Claims, InformationRequests, Users, Documents, Outbox, Timeline, Notifications, ProcessedMessages`
  - `static class SeedData { Task SeedAsync(ClaimsDbContext db, bool sampleClaims, DateTimeOffset now); }`. It always seeds the 4 users (Global Constraints) with fixed GUIDs, exposed as `SeedData.AliceId`, `BobId`, `OliviaId`, `OmarId`. When `sampleClaims` is true it adds about 12 claims spread over markets, types and statuses, some older than 14 days.

**Mapping decisions:**
- `Claim.Version` uses `.IsConcurrencyToken()`.
- `Motor` and `Property` are `OwnsOne` (nullable owned).
- `InformationRequests` are a `HasMany` through the backing field.
- `DomainEvents` are ignored.
- Index on `(Status, AssignedOfficerId)`, plus an index on `ClaimantId`.
- `ConfigureConventions`: `DateTimeOffset` → `DateTimeOffsetToBinaryConverter`, and enums → string.
- Override `SaveChangesAsync`: for each tracked `Claim` with `DomainEvents`, add one `OutboxMessage` per event (`EventType = evt.GetType().Name`, `Payload = JsonSerializer.Serialize(evt, evt.GetType(), web options)`) and one `ClaimTimelineEntry` (`Summary = evt.Summary`). Then `ClearDomainEvents()` and call `base`. The outbox row and the state change are therefore one transaction.

- [ ] **Step 1: Write failing tests**, using `ClaimsApiFactory.Services.CreateScope()` to get `ClaimsDbContext`:
  - `Saving_submitted_claim_writes_one_outbox_row_and_timeline_entry`: `Outbox.Single().EventType == "ClaimSubmitted"`, `PublishedAt == null`
  - `Concurrent_pickup_from_two_contexts_throws_DbUpdateConcurrencyException`: load the same claim in two scopes, `PickUp` with Olivia in scope A and save, then `PickUp` with Omar in scope B and save → `Assert.ThrowsAsync<DbUpdateConcurrencyException>`
  - `Seed_creates_four_users_and_no_claims_when_sampleClaims_false`
  - `Liability_sum_over_long_minor_translates_on_sqlite`: `db.Claims.SumAsync(c => c.ReserveAmountMinor)` does not throw
- [ ] **Step 2:** Run `dotnet test backend/Claims.slnx --filter "FullyQualifiedName~Persistence"`. Expected: FAIL.
- [ ] **Step 3:** Implement the entities, the context, the seeding and the `Program.cs` wiring.
- [ ] **Step 4:** Run the filter, then the whole suite. Expected: all pass.
- [ ] **Step 5:** Add a journal entry, then commit: `git commit -m "feat(persistence): sqlite context, transactional outbox, timeline, seed data"`

---

### Task 4: Demo authentication and role policies (≈15 min, P0)

**Files:**
- Create: `backend/src/Claims.Api/Auth/{AuthEndpoints,TokenService,CurrentUser}.cs`
- Modify: `Program.cs` (JwtBearer, policies `"Claimant"` and `"Officer"` requiring the role claim, `AddProblemDetails`), `appsettings.json` (`Jwt:Issuer="claims-api"`, `Jwt:Audience="claims-web"`, `Jwt:SigningKey` = a 32+ char dev key, `Jwt:LifetimeMinutes=480`)
- Modify: `tests/.../ClaimsApiFactory.cs`, adding `Task<HttpClient> ClientForAsync(string email)` (logs in and sets the bearer header)
- Test: `backend/tests/Claims.Tests/Api/AuthTests.cs`

**Interfaces:**
- Produces: `record LoginRequest(string Email)`, `record UserDto(Guid Id, string Email, string DisplayName, UserRole Role)` and `record LoginResponse(string Token, UserDto User)`. `POST /api/auth/login` takes a `LoginRequest` and returns `200 LoginResponse`, or 401 for an unknown email. `GET /api/me` returns `UserDto`. `class CurrentUser` (scoped) has `Guid Id`, `UserRole Role`, `bool IsOfficer`, and is read from the `sub` and `role` claims. Endpoint groups later use `.RequireAuthorization("Claimant")` or `("Officer")`.

- [ ] **Step 1: Write failing tests:**
  - `Login_known_email_returns_token_and_role`: the role for `olivia@officer.demo` is `"ClaimsOfficer"`
  - `Login_unknown_email_returns_401`
  - `Me_without_token_returns_401`
  - `Me_with_token_returns_user`
- [ ] **Step 2:** Run `dotnet test backend/Claims.slnx --filter "FullyQualifiedName~AuthTests"`. Expected: FAIL.
- [ ] **Step 3:** Implement the endpoints, `TokenService.Issue(User) -> string`, `CurrentUser`, and the policies.
- [ ] **Step 4:** Run the filter. Expected: all pass.
- [ ] **Step 5:** Add a journal entry, then commit: `git commit -m "feat(auth): demo JWT login and role policies"`

---

### Task 5: Claimant API: submit, list, detail, respond (≈25 min, P0)

**Files:**
- Create: `backend/src/Claims.Api/Claims/{ClaimDtos,ClaimantEndpoints,ClaimQueries}.cs`, `backend/src/Claims.Api/Errors/DomainExceptionHandler.cs`
- Modify: `Program.cs` (`AddExceptionHandler<DomainExceptionHandler>()`, `ConfigureHttpJsonOptions` with string enums, map the endpoints, register `TimeProvider.System`)
- Test: `backend/tests/Claims.Tests/Api/ClaimantApiTests.cs`

**Interfaces:**
- Consumes: `Claim`, `Money`, `CurrentUser`, `ClaimsDbContext`.
- Produces (DTOs, money as `decimal`):
  - `record SubmitClaimRequest(ClaimType Type, Market Market, string PolicyNumber, DateOnly IncidentDate, string Description, decimal ClaimedAmount, MotorDetails? Motor, PropertyDetails? Property)`
  - `record ClaimSummaryDto(Guid Id, string Reference, ClaimType Type, Market Market, ClaimStatus Status, ClaimPriority Priority, decimal ClaimedAmount, decimal Reserve, Guid? AssignedOfficerId, string? AssignedOfficerName, DateTimeOffset SubmittedAt, int AgeDays)`
  - `record ClaimDetailDto(ClaimSummaryDto Summary, string PolicyNumber, DateOnly IncidentDate, string Description, MotorDetails? Motor, PropertyDetails? Property, decimal? SettledAmount, string? DecisionNotes, IReadOnlyList<InformationRequestDto> InformationRequests, IReadOnlyList<DocumentDto> Documents, IReadOnlyList<TimelineEntryDto> Timeline)`. The timeline is ordered by `OccurredAt` ascending.
  - `record InformationRequestDto(Guid Id, string Question, DateTimeOffset RequestedAt, string? Response, DateTimeOffset? RespondedAt)`, `record DocumentDto(Guid Id, string FileName, string ContentType, long SizeBytes, DateTimeOffset UploadedAt)`, `record TimelineEntryDto(string EventType, string Summary, DateTimeOffset OccurredAt)`
  - `record RespondRequest(string Response)`
  - `ClaimQueries.GetDetailAsync(ClaimsDbContext db, Guid claimId, CurrentUser user, DateTimeOffset now) -> Task<ClaimDetailDto>`. It throws `NotFoundException` when the claim is missing, **or** when `user` is a claimant and `claim.ClaimantId != user.Id`. Task 6 reuses it for officers.
  - Endpoints:
    - `POST /api/claims` (Claimant) → `201` + `Location: /api/claims/{id}` + `ClaimDetailDto`
    - `GET /api/claims/mine` (Claimant) → `ClaimSummaryDto[]`, newest first
    - `GET /api/claims/{id}` (any authenticated user) → `ClaimDetailDto`
    - `POST /api/claims/{id}/information-requests/{requestId}/response` (Claimant) → `200 ClaimDetailDto`
  - `DomainExceptionHandler`: `ClaimValidationException`→400, `InvalidClaimTransitionException`→409, `DbUpdateConcurrencyException`→409 (title "The claim was changed by someone else; reload and retry"), `NotFoundException`→404. All are `ProblemDetails`.

- [ ] **Step 1: Write failing tests**, each using `ClientForAsync("alice@claimant.demo")` unless noted otherwise:
  - `Submit_motor_claim_returns_201_with_Submitted_status_and_reference`: `Reference` starts with `"CLM-"` and `ClaimedAmount == 2500.00m`
  - `Submit_with_three_decimal_amount_returns_400`
  - `Submit_property_claim_without_property_details_returns_400`
  - `Submit_as_officer_returns_403`
  - `Mine_returns_only_callers_claims`: Alice submits 2 and Bob submits 1 → Alice sees 2
  - `Detail_of_other_claimants_claim_returns_404`: Bob GETs Alice's id → 404
  - `Detail_includes_submitted_timeline_entry`
- [ ] **Step 2:** Run `dotnet test backend/Claims.slnx --filter "FullyQualifiedName~ClaimantApiTests"`. Expected: FAIL.
- [ ] **Step 3:** Implement the DTO mapping (`Money.FromMinor`), the endpoints and the exception handler. Use `TimeProvider.GetUtcNow()` for `now`.
- [ ] **Step 4:** Run the filter. Expected: all pass. (The respond endpoint is tested in Task 6, because it needs an officer request first.)
- [ ] **Step 5:** Add a journal entry, then commit: `git commit -m "feat(api): claimant submit, list, detail, respond"`

---

### Task 6: Officer API: queue, pickup, request info, reserve, settle, reject (≈25 min, P0)

**Files:**
- Create: `backend/src/Claims.Api/Claims/OfficerEndpoints.cs`
- Modify: `Claims/ClaimDtos.cs`, `Claims/ClaimQueries.cs`
- Test: `backend/tests/Claims.Tests/Api/OfficerApiTests.cs`

**Interfaces:**
- Consumes: `ClaimQueries.GetDetailAsync`, and the domain methods from Task 2.
- Produces (all under `.RequireAuthorization("Officer")`):
  - `GET /api/claims?status=&market=&type=&priority=&assigned=(me|unassigned|any)&page=1&pageSize=20` → `PagedResult<ClaimSummaryDto>` (`record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total)`). The order is priority (High first), then `SubmittedAt` ascending (oldest first). `pageSize` is capped at 100.
  - `POST /api/claims/{id}/pickup` → `ClaimDetailDto`
  - `POST /api/claims/{id}/information-requests` body `record RequestInformationRequest(string Question)` → `201 ClaimDetailDto`
  - `PUT /api/claims/{id}/reserve` body `record AdjustReserveRequest(decimal Amount)` → `ClaimDetailDto`
  - `POST /api/claims/{id}/settle` body `record SettleRequest(decimal Amount, string? Notes)` → `ClaimDetailDto`
  - `POST /api/claims/{id}/reject` body `record RejectRequest(string Reason)` → `ClaimDetailDto`
- Test helper (in the test class): `Task<Guid> SubmitAsAliceAsync()`.

- [ ] **Step 1: Write failing tests:**
  - `Queue_unassigned_lists_new_claim_and_claimant_gets_403`
  - `Pickup_moves_to_UnderReview_and_assigns_caller`
  - `Second_pickup_by_other_officer_returns_409`
  - `Parallel_pickups_exactly_one_succeeds`: `Task.WhenAll` of Olivia and Omar POSTing pickup → status codes `{200, 409}`
  - `Request_info_then_claimant_responds_returns_to_UnderReview`: covers the Task 5 respond endpoint, with the status sequence `InformationRequested` → `UnderReview`
  - `Claimant_responding_on_other_claimants_claim_gets_404`
  - `Settle_by_non_assigned_officer_returns_409`
  - `Settle_above_claimed_returns_400`
  - `Settle_closes_claim_and_reserve_is_zero`
  - `Reject_without_reason_returns_400`
  - `Queue_orders_high_priority_first` (set priority directly via db scope + `ApplyTriage`)
- [ ] **Step 2:** Run `dotnet test backend/Claims.slnx --filter "FullyQualifiedName~OfficerApiTests"`. Expected: FAIL.
- [ ] **Step 3:** Implement the endpoints. Each command follows this pattern: load the claim with its `InformationRequests`, call the domain method with `currentUser.Id` and `now`, `SaveChangesAsync`, then return `GetDetailAsync`.
- [ ] **Step 4:** Run the filter, then the whole suite. Expected: all pass.
- [ ] **Step 5:** Add a journal entry, then commit: `git commit -m "feat(api): officer queue and claim decision workflow"`

---

### Task 7: Supporting documents (≈15 min, P0)

**Files:**
- Create: `backend/src/Claims.Api/Documents/DocumentEndpoints.cs`, `backend/src/Claims.Api/Infrastructure/Documents/DocumentStorage.cs`
- Modify: `appsettings.json` (`Documents:StoragePath = "App_Data/documents"`, `Documents:MaxBytes = 10485760`)
- Test: `backend/tests/Claims.Tests/Api/DocumentApiTests.cs`

**Interfaces:**
- Produces:
  - `POST /api/claims/{id}/documents` (multipart field `file`, caller must be the owner claimant or an officer) → `201 DocumentDto`
  - `GET /api/claims/{id}/documents/{documentId}` → the file stream, with the stored content type and `Content-Disposition: attachment; filename=<stored FileName>`
  - `class DocumentStorage { Task<string> SaveAsync(Stream content, CancellationToken ct); Stream OpenRead(string storageKey); }`. The storage key is `"{Guid:N}.bin"`, and the original name is never used as a path.
- **Validation:** the size must be ≤ `MaxBytes`. The content type must be one of `application/pdf`, `image/jpeg`, `image/png`, **and** the file's magic bytes must match (`%PDF`, `FF D8 FF`, `89 50 4E 47`). The stored `FileName` is `Path.GetFileName(name)` truncated to 255 characters. `claim.RecordDocument(...)` adds the timeline entry.

- [ ] **Step 1: Write failing tests:**
  - `Owner_uploads_pdf_and_it_appears_in_detail`
  - `Upload_traversal_filename_is_stored_as_basename`: `"../../evil.pdf"` → `FileName == "evil.pdf"`
  - `Upload_exe_bytes_named_pdf_returns_400`
  - `Upload_over_10MB_returns_400`
  - `Other_claimant_upload_and_download_return_404`
  - `Upload_to_settled_claim_returns_409`
- [ ] **Step 2:** Run `dotnet test backend/Claims.slnx --filter "FullyQualifiedName~DocumentApiTests"`. Expected: FAIL.
- [ ] **Step 3:** Implement. Set `.DisableAntiforgery()` on the upload endpoint (bearer auth, no cookies). Set the Kestrel/form limit just above `MaxBytes`, so the 400 comes from our check.
- [ ] **Step 4:** Run the filter. Expected: all pass.
- [ ] **Step 5:** Add a journal entry, then commit: `git commit -m "feat(api): claim document upload and download"`

---

### Task 8: Workload and liability reporting (≈20 min, P0)

**Files:**
- Create: `backend/src/Claims.Api/Reporting/{ReportingEndpoints,WorkloadQueries,LiabilityQueries}.cs`
- Test: `backend/tests/Claims.Tests/Api/ReportingApiTests.cs`

**Interfaces (all Officer-only):**
- `GET /api/workload/me` → `record MyWorkloadDto(int OpenAssigned, int UnderReview, int InformationRequested, int OverSla, int? OldestOpenAgeDays, int ClosedLast30Days, double? AvgDaysToClose)`
- `GET /api/workload/team` → `record TeamWorkloadDto(int Unassigned, int? OldestUnassignedAgeDays, IReadOnlyList<OfficerWorkloadDto> Officers)` with `record OfficerWorkloadDto(Guid OfficerId, string Name, int OpenAssigned, int OverSla, int ClosedLast30Days)`. Every officer is listed, including those with zero claims.
- `GET /api/liability/summary` → `record LiabilitySummaryDto(string ReportingCurrency /* "GBP" */, int OpenClaims, decimal OutstandingReserve, decimal OutstandingClaimed, IReadOnlyList<LiabilityBreakdownDto> ByMarket, IReadOnlyList<LiabilityBreakdownDto> ByType, IReadOnlyList<LiabilityBreakdownDto> ByStatus, int SettledLast30Days, decimal SettledAmountLast30Days)` with `record LiabilityBreakdownDto(string Key, int OpenClaims, decimal OutstandingReserve)`. `ByMarket` lists all 6 markets, including zeros.
- Definitions: "open" = `Status ∉ {Settled, Rejected}`. Over SLA = `now - SubmittedAt > 14 days` while open (Assumption 9). Both are computed with `TimeProvider`. The aggregates are SQL `GroupBy`/`Sum` over the `*Minor` columns.
- Test seam: the factory replaces `TimeProvider` with a settable `FakeTimeProvider` (`Microsoft.Extensions.TimeProvider.Testing`), exposed as `factory.Clock`.

- [ ] **Step 1: Write failing tests.** Each builds its own data: the factory has no sample claims and uses the fake clock.
  - `Liability_sums_reserves_of_open_claims_only_to_the_penny`: three claims submitted at £1,000.01, £2,000.00 and £500.00. Apply triage to all three, then settle the £500 claim at £400 → `OutstandingReserve == 3000.01m`, `OpenClaims == 2`, `SettledAmountLast30Days == 400m`, the UK row of `ByMarket` has the right value, and `ByMarket.Count == 6`.
  - `Workload_me_counts_over_sla_after_15_days`: pick up a claim, advance the clock 15 days → `OverSla == 1`
  - `Team_workload_lists_both_officers_and_unassigned_count`
  - `Reporting_as_claimant_returns_403`
- [ ] **Step 2:** Run `dotnet test backend/Claims.slnx --filter "FullyQualifiedName~ReportingApiTests"`. Expected: FAIL.
- [ ] **Step 3:** Implement the queries and endpoints.
- [ ] **Step 4:** Run the filter and the whole suite. Expected: all pass.
- [ ] **Step 5:** Add a journal entry, then commit: `git commit -m "feat(api): officer workload and liability exposure reporting"`

---

### Task 9: Event pipeline: outbox dispatcher, in-memory transport, triage and notification handlers (≈30 min, P1)

**Files:**
- Create: `backend/src/Claims.Api/Infrastructure/Messaging/{EventEnvelope,IMessageTransport,IEventHandler,EventDispatcher,OutboxDispatcherService,InMemoryTransport}.cs`, `backend/src/Claims.Api/Handlers/{TriageHandler,NotificationHandler}.cs`, `backend/src/Claims.Api/Notifications/NotificationEndpoints.cs`
- Modify: `Program.cs` (register by `Messaging:Transport`), `appsettings.json` (`Messaging:Transport = "InMemory"`, `Messaging:OutboxPollMs = 500`)
- Create: `backend/tests/Claims.Tests/Api/Eventually.cs`
- Test: `backend/tests/Claims.Tests/Api/EventPipelineTests.cs`

**Interfaces:**
- `record EventEnvelope(Guid EventId, string EventType, Guid ClaimId, DateTimeOffset OccurredAt, string Payload)`. `EventId` = `OutboxMessage.Id`.
- `interface IMessageTransport { Task PublishAsync(EventEnvelope envelope, CancellationToken ct); }`
- `interface IEventHandler { string Name { get; } bool CanHandle(string eventType); Task HandleAsync(EventEnvelope envelope, ClaimsDbContext db, CancellationToken ct); }`. Handlers mutate `db` but **do not save**.
- `class EventDispatcher { Task DispatchAsync(EventEnvelope envelope, CancellationToken ct); }`. For each handler where `CanHandle` is true, in a fresh DI scope: skip if `ProcessedMessages` already has `(EventId, Name)`. Otherwise run the handler, add a `ProcessedMessage`, and save once. This makes the idempotency marker and the side effect atomic. If saving hits a PK violation on `ProcessedMessage` (race), treat it as already processed.
- `class OutboxDispatcherService : BackgroundService` with `public Task<int> PublishPendingAsync(CancellationToken ct)`. It takes up to 50 rows with `PublishedAt == null`, ordered by `OccurredAt`. It publishes each row and sets `PublishedAt`. On failure it increments `Attempts`, leaves the row unpublished, and stops the batch so per-claim order is kept.
- `class InMemoryTransport : BackgroundService, IMessageTransport` is an unbounded `Channel<EventEnvelope>`. The reader loop calls `EventDispatcher.DispatchAsync`. It is registered as a singleton and is resolvable as both interfaces.
- `TriageHandler` (`Name = "triage"`, handles `ClaimSubmitted`): loads the claim, `TriagePolicy.Assess`, `ApplyTriage(now)`. The resulting `ClaimTriaged` goes into the outbox in the same save (via the Task 3 override).
- `NotificationHandler` (`Name = "notifications"`): `ClaimAssigned` → claimant "Your claim {Reference} is being reviewed". `InformationRequested` → claimant "More information is needed on {Reference}". `InformationProvided` → assigned officer "{Reference}: claimant responded". `ClaimSettled` → claimant "{Reference} settled for £{amount:N2}". `ClaimRejected` → claimant "{Reference} was rejected: {Reason}".
- `GET /api/notifications?unreadOnly=true` → `record NotificationDto(Guid Id, Guid ClaimId, string Message, DateTimeOffset CreatedAt, bool Read)[]` for the current user, newest first, max 50. `POST /api/notifications/{id}/read` → 204 (404 if the notification is not the caller's).
- Test helper `Eventually.AssertAsync(Func<Task<bool>> condition, TimeSpan? timeout = null /* 5s */)` polls every 100 ms and fails with a message on timeout.

- [ ] **Step 1: Write failing tests:**
  - `Submitted_claim_is_triaged_asynchronously`: right after POST, `Priority == Unassessed`. Then `Eventually` GET shows `Priority == High` for a £12,000 claim and `Reserve == 12000m`, and the timeline contains `"ClaimTriaged"`.
  - `Request_info_notifies_claimant`: eventually Alice's `/api/notifications` contains one message with the claim reference.
  - `Same_envelope_dispatched_twice_creates_one_notification`: build an envelope for an `InformationRequested` outbox row and call `EventDispatcher.DispatchAsync` twice directly → exactly 1 notification for that claim.
  - `Outbox_rows_are_marked_published`: eventually `Outbox.All(o => o.PublishedAt != null)`.
  - `Marking_other_users_notification_read_returns_404`
- [ ] **Step 2:** Run `dotnet test backend/Claims.slnx --filter "FullyQualifiedName~EventPipelineTests"`. Expected: FAIL.
- [ ] **Step 3:** Implement. Deserialize payloads with `JsonSerializer.Deserialize<T>` using the same web options as Task 3.
- [ ] **Step 4:** Run the filter and the whole suite **3 times** (to check for flakiness). Expected: all pass every time.
- [ ] **Step 5:** Add a journal entry, then commit: `git commit -m "feat(events): transactional outbox dispatch, idempotent triage and notification consumers"`

---

### Task 10: Azure Service Bus transport and local emulator (≈25 min, P1)

**Files:**
- Create: `backend/src/Claims.Api/Infrastructure/Messaging/{ServiceBusTransport,ServiceBusConsumerService,ServiceBusMessageMapper,EnvelopeSerializer,ServiceBusOptions}.cs`, `backend/src/Claims.Api/appsettings.ServiceBus.json`
- Create: `docker-compose.yml` (the Service Bus emulator), `servicebus-emulator/Config.json` (the emulator's entity definitions)
- Modify: `Program.cs`. When `Messaging:Transport == "ServiceBus"`, register a singleton `ServiceBusClient`, register `ServiceBusTransport` as `IMessageTransport`, and add the hosted `ServiceBusConsumerService`. Do **not** register `InMemoryTransport`.
- Modify: `Infrastructure/Messaging/EventDispatcher.cs` (add an optional handler filter, described below)
- Test: `backend/tests/Claims.Tests/Messaging/EnvelopeSerializerTests.cs`, `backend/tests/Claims.Tests/Messaging/ServiceBusMessageMapperTests.cs`

**Interfaces:**
- Consumes: `EventEnvelope`, `IMessageTransport`, `EventDispatcher` (Task 9).
- Changes `EventDispatcher.DispatchAsync(EventEnvelope envelope, CancellationToken ct, string? onlyHandler = null)`. When `onlyHandler` is set, only the handler with that `Name` runs. `InMemoryTransport` keeps passing `null`, so the Task 9 tests are unchanged.
- `static class EnvelopeSerializer { BinaryData Serialize(EventEnvelope e); EventEnvelope Deserialize(BinaryData body); }`
- `static class ServiceBusMessageMapper { ServiceBusMessage ToMessage(EventEnvelope e); }`. The mapping is:
  - `MessageId = EventId.ToString()`, so the topic's **duplicate detection** drops re-sends after an outbox retry.
  - `SessionId = ClaimId.ToString()`, so each claim's events are processed **in order**.
  - `Subject = EventType`, which the subscription filters use.
  - `ContentType = "application/json"`, and the body is `EnvelopeSerializer.Serialize(e)`.
- `ServiceBusTransport : IMessageTransport, IAsyncDisposable` uses one `ServiceBusSender` for `Topic` and awaits `SendMessageAsync`. A failure throws, so the outbox row stays unpublished.
- `ServiceBusConsumerService : BackgroundService` starts one `ServiceBusSessionProcessor` per entry in `Subscriptions`, with `AutoCompleteMessages = false`, `MaxConcurrentSessions = 8` and `MaxConcurrentCallsPerSession = 1`. For each message it deserializes, then calls `DispatchAsync(envelope, ct, onlyHandler: <subscription's handler name>)`. If that succeeds it calls `CompleteMessageAsync`; if it throws, it calls `AbandonMessageAsync` and logs. After `MaxDeliveryCount` (10) attempts the broker dead-letters the message. Combined with the idempotent dispatcher, this gives effectively-once side effects.
- `class ServiceBusOptions { string ConnectionString; string Topic = "claim-events"; Dictionary<string,string> Subscriptions /* subscription name -> handler Name */; }`, bound from `Messaging:ServiceBus`.
- Entities (in the emulator `Config.json`, and in the same shape for a real namespace):
  - topic `claim-events` with `RequiresDuplicateDetection = true` and a 10-minute duplicate-detection window.
  - subscription `triage`: `RequiresSession = true`, `MaxDeliveryCount = 10`, SQL filter `sys.Label = 'ClaimSubmitted'`.
  - subscription `notifications`: `RequiresSession = true`, `MaxDeliveryCount = 10`, SQL filter `sys.Label IN ('ClaimAssigned','InformationRequested','InformationProvided','ClaimSettled','ClaimRejected')`.
  - One subscription per consumer means each consumer gets its own copy of the event, its own retries and its own dead-letter queue.
- Config `appsettings.ServiceBus.json`: `{ "Messaging": { "Transport": "ServiceBus", "ServiceBus": { "ConnectionString": "Endpoint=sb://localhost;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=SAS_KEY_VALUE;UseDevelopmentEmulator=true;", "Topic": "claim-events", "Subscriptions": { "triage": "triage", "notifications": "notifications" } } } }`. This is the emulator's public, well-known connection string, so it is safe to commit. For a real Azure namespace, the connection string comes from the env var `Messaging__ServiceBus__ConnectionString` (or user-secrets) and is **never committed**. The config is enabled with `--environment ServiceBus`.
- `docker-compose.yml` has two services:
  - `servicebus-emulator`: image `mcr.microsoft.com/azure-messaging/servicebus-emulator:latest`, ports `5672:5672`, mounts `./servicebus-emulator/Config.json` to `/ServiceBus_Emulator/ConfigFiles/Config.json`, env `ACCEPT_EULA=Y`, `SQL_SERVER=sqledge`, `MSSQL_SA_PASSWORD`.
  - `sqledge`: image `mcr.microsoft.com/azure-sql-edge:latest`, the emulator's required backing store.
  - The emulator is configured only from `Config.json`; it does not accept management (admin) API calls. Before running it, check that `Config.json` matches the current emulator schema (`UserConfig.Namespaces[].Topics[].Subscriptions[].Rules[]`).

- [ ] **Step 1: Write failing tests:**
  - `Envelope_round_trips_through_serializer`: every field is equal after `Deserialize(Serialize(e))`.
  - `Message_uses_event_id_as_MessageId_claim_id_as_SessionId_and_type_as_Subject`
  - `Dispatch_with_onlyHandler_runs_just_that_handler`: dispatch an `InformationRequested` envelope with `onlyHandler: "triage"` → no notification is created.
- [ ] **Step 2:** Run `dotnet test backend/Claims.slnx --filter "FullyQualifiedName~Messaging"`. Expected: FAIL.
- [ ] **Step 3:** Add the `Azure.Messaging.ServiceBus` (7.x) package. Implement the serializer, the mapper, the dispatcher filter, the transport, the consumer, the options, the compose file, the emulator config and `appsettings.ServiceBus.json`.
- [ ] **Step 4:** Run the whole suite. Expected: all pass (the tests still use InMemory).
- [ ] **Step 5: Manual verification (needs Docker or a real Azure namespace; this machine has neither set up).**
  - With the emulator: run `docker compose up -d`, then `dotnet run --project backend/src/Claims.Api --environment ServiceBus`.
  - Submit a claim through Scalar. Expected: the claim shows `Priority != Unassessed` within about 2 s, and the API log shows the `triage` and `notifications` processors completing messages.
  - Then make the `NotificationHandler` throw temporarily. Expected: the message is retried and ends up in `claim-events/Subscriptions/notifications/$DeadLetterQueue`, while triage is unaffected.
  - Alternatively, use a Standard-tier namespace created with `az servicebus namespace create --sku Standard` (Basic has no topics) plus the entities listed above.
  - **If neither is available, record "Service Bus path compiled and unit-tested but not run end-to-end" in the journal and the README. Do not claim that it was verified.**
- [ ] **Step 6:** Add a journal entry that records the Kafka → Service Bus override and its reasoning (Assumption 13). Then commit: `git commit -m "feat(events): azure service bus transport with session-ordered, per-consumer subscriptions"`

---

### Task 11: API contract (OpenAPI document, Scalar UI, export) (≈10 min, P1)

**Files:**
- Modify: `Claims.Api.csproj` (add `Microsoft.AspNetCore.OpenApi`, `Scalar.AspNetCore`, and `Microsoft.Extensions.ApiDescription.Server` with `<OpenApiDocumentsDirectory>../../../docs</OpenApiDocumentsDirectory>` and `<OpenApiGenerateDocumentsOnBuild>true</OpenApiGenerateDocumentsOnBuild>`), `Program.cs` (`AddOpenApi()` with a bearer security scheme transformer, `MapOpenApi()`, `MapScalarApiReference()`). Add `.WithName()`, `.WithTags()` and `.Produces<T>()`/`.ProducesProblem()` to every endpoint.
- Test: `backend/tests/Claims.Tests/Api/OpenApiTests.cs`

- [ ] **Step 1: Write failing test.** `OpenApi_document_lists_core_paths`: GET `/openapi/v1.json` contains `"/api/claims"`, `"/api/claims/{id}/pickup"` and `"/api/liability/summary"`, and declares a `bearer` security scheme.
- [ ] **Step 2:** Run `dotnet test backend/Claims.slnx --filter "FullyQualifiedName~OpenApiTests"`. Expected: FAIL.
- [ ] **Step 3:** Implement. The generated document file name must be `docs/openapi.json` (rename via `<OpenApiGenerateDocumentsOptions>--file-name openapi</OpenApiGenerateDocumentsOptions>` if the default is `Claims.Api.json`).
- [ ] **Step 4:** Run `dotnet build backend/Claims.slnx && dotnet test backend/Claims.slnx`. Expected: `docs/openapi.json` exists and all tests pass. Manual check: `/scalar/v1` loads while the app is running.
- [ ] **Step 5:** Add a journal entry, then commit: `git commit -m "feat(api): openapi contract with scalar UI, exported to docs"`

---

### Task 12: Angular shell: auth, role routing, typed API (≈25 min, P2)

**Files:**
- Create: `frontend/` with `npx @angular/cli@21 new frontend --routing --style=scss --ssr=false --skip-git`, then `ng add @angular/material`, `npm i -D openapi-typescript`
- Create: `frontend/proxy.conf.json` (`/api` → `http://localhost:5080`, wired into `angular.json` serve options), and add a package script `"gen:api": "openapi-typescript ../docs/openapi.json -o src/app/core/api/schema.d.ts"`
- Create: `src/app/core/auth/{auth.service,auth.interceptor,role.guard}.ts`, `src/app/core/api/{schema.d.ts (generated),api-types.ts}`, `src/app/features/login/login.component.ts`, `src/app/app.routes.ts`, `src/app/app.config.ts`, `src/app/shell/shell.component.ts` (toolbar with user name, role, logout, notifications slot)
- Test: `src/app/core/auth/role.guard.spec.ts`, `src/app/core/auth/auth.interceptor.spec.ts`

**Interfaces:**
- `api-types.ts` re-exports named aliases from the generated schema: `export type ClaimDetail = components['schemas']['ClaimDetailDto']`, and likewise `ClaimSummary` (`ClaimSummaryDto`), `SubmitClaimRequest`, `PagedClaims` (the generic's generated schema name, e.g. `PagedResultOfClaimSummaryDto`, so check `schema.d.ts`), `MyWorkload` (`MyWorkloadDto`), `TeamWorkload` (`TeamWorkloadDto`), `LiabilitySummary` (`LiabilitySummaryDto`), `AppNotification` (`NotificationDto`), `AuthUser` (`UserDto`), `LoginResponse`, and `UserRole = 'Claimant' | 'ClaimsOfficer'`.
- `AuthService` (`providedIn: 'root'`): `readonly user: Signal<AuthUser | null>`, `token(): string | null`, `login(email: string): Observable<AuthUser>`, `logout(): void`. The token and user are kept in `sessionStorage` under key `claims.auth`.
- `authInterceptor: HttpInterceptorFn` adds `Authorization: Bearer` to `/api/` requests. On a 401 it calls `logout()` and navigates to `/login`.
- `roleGuard(role: UserRole): CanMatchFn` returns `true` when `user()?.role === role`. Otherwise it returns `UrlTree` `/login`.
- Routes: `''` → redirect component that navigates to `/claimant` or `/officer` by role (or to `/login`). `login`. `claimant` with `canMatch: [roleGuard('Claimant')]` and `loadChildren` → `features/claimant/claimant.routes`. `officer` with `canMatch: [roleGuard('ClaimsOfficer')]` and `loadChildren` → `features/officer/officer.routes`.
- The login page shows the 4 seeded demo users as buttons. No free-text input is needed.

- [ ] **Step 1: Write failing tests:**
  - `roleGuard allows matching role`
  - `roleGuard redirects claimant away from officer area`: the result is a `UrlTree` whose string is `/login`
  - `interceptor adds bearer header to /api calls only`
  - `interceptor logs out on 401`
- [ ] **Step 2:** Run `cd frontend && npx ng test --watch=false`. Expected: FAIL.
- [ ] **Step 3:** Implement. Run `npm run gen:api` after Task 11's build has produced `docs/openapi.json`.
- [ ] **Step 4:** Run `npx ng test --watch=false && npx ng build`. Expected: tests pass and the build succeeds.
- [ ] **Step 5:** Add a journal entry, then commit: `git commit -m "feat(web): angular shell with demo login, role-guarded lazy areas, typed API"`

---

### Task 13: Claimant UI (≈30 min, P2)

**Files:**
- Create: `src/app/features/claimant/claimant.routes.ts`, `claims-list.component.ts`, `new-claim.component.ts`, `claim-detail.component.ts`, `src/app/core/api/claims-api.service.ts`, `src/app/shared/{status-chip,timeline}.component.ts`
- Test: `src/app/core/api/claims-api.service.spec.ts`, `src/app/features/claimant/new-claim.component.spec.ts`

**Interfaces:**
- `ClaimsApiService`: `mine(): Observable<ClaimSummary[]>`, `get(id: string): Observable<ClaimDetail>`, `submit(req: SubmitClaimRequest): Observable<ClaimDetail>`, `respond(id: string, requestId: string, response: string): Observable<ClaimDetail>`, `upload(id: string, file: File): Observable<unknown>`, `downloadUrl(id: string, docId: string): string`. Task 14 also uses `get`.
- Routes: `''` → list, `new` → form, `:id` → detail.
- **New claim form** (reactive, typed): the type toggle shows the motor fields (registration, third party) or the property fields (address, damage type). Validators: the amount is > 0 with ≤ 2 dp, and the incident date is not in the future. On success it navigates to the detail page.
- **Detail page:** status chip, summary, timeline, open info requests each with a response textarea, a document list with download links, and an upload input (accept `.pdf,.jpg,.jpeg,.png`). **While `priority === 'Unassessed'` it re-fetches every 3 s** (RxJS `timer` + `switchMap` + `takeWhile`) and shows "Assessing your claim…" (Assumption 11). It shows the ProblemDetails `title` on 400/409.

- [ ] **Step 1: Write failing tests:**
  - `submit posts to /api/claims` (HttpTestingController: method POST, body `type: 'Motor'`)
  - `new-claim form invalid when property type selected without address`
  - `new-claim form rejects 3-decimal amount`
- [ ] **Step 2:** Run `npx ng test --watch=false`. Expected: FAIL.
- [ ] **Step 3:** Implement with Angular Material (table/list, form fields, chips, stepper not needed).
- [ ] **Step 4:** Run `npx ng test --watch=false && npx ng build`. Expected: pass. Manual check: with the API and `npx ng serve` running, log in as Alice, submit a motor claim, and see the priority switch from "Assessing…" to `Normal`/`High` without a reload.
- [ ] **Step 5:** Add a journal entry, then commit: `git commit -m "feat(web): claimant submit, track, respond and upload"`

---

### Task 14: Officer UI and notifications (≈30 min, P2)

**Files:**
- Create: `src/app/features/officer/officer.routes.ts`, `queue.component.ts`, `officer-claim-detail.component.ts`, `dashboard.component.ts`, `src/app/core/api/{officer-api,reporting-api,notifications}.service.ts`, `src/app/shared/notifications-bell.component.ts`
- Modify: `shell.component.ts` (embed the bell)
- Test: `src/app/core/api/officer-api.service.spec.ts`, `src/app/shared/notifications-bell.component.spec.ts`

**Interfaces:**
- `OfficerApiService`: `queue(filter: { status?: string; market?: string; type?: string; priority?: string; assigned?: 'me'|'unassigned'|'any'; page?: number }): Observable<PagedClaims>`, `pickup(id)`, `requestInfo(id, question)`, `adjustReserve(id, amount: number)`, `settle(id, amount: number, notes?: string)`, `reject(id, reason)`. Each returns `Observable<ClaimDetail>`.
- `ReportingApiService`: `myWorkload(): Observable<MyWorkload>`, `teamWorkload(): Observable<TeamWorkload>`, `liability(): Observable<LiabilitySummary>`
- `NotificationsService`: `readonly unread: Signal<AppNotification[]>`. It polls `GET /api/notifications?unreadOnly=true` every 15 s while logged in. `markRead(id): void`.
- Routes: `''` → queue (tabs: Unassigned / Mine, plus filters for market, type and priority), `claims/:id` → detail, `dashboard`.
- **Detail page actions:** they are enabled according to status and assignment, mirroring the domain rules in Task 2. A 409 shows the ProblemDetails title and re-fetches.
- **Dashboard:** "My workload" cards, a team table (officer, open, over SLA, closed in 30 days), and liability (outstanding reserve total, plus by-market, by-type and by-status tables in GBP).

- [ ] **Step 1: Write failing tests:**
  - `pickup posts to /api/claims/{id}/pickup`
  - `queue maps filter to query params`: `assigned=unassigned&market=UK`
  - `bell shows unread count from service`
- [ ] **Step 2:** Run `npx ng test --watch=false`. Expected: FAIL.
- [ ] **Step 3:** Implement.
- [ ] **Step 4:** Run `npx ng test --watch=false && npx ng build`. Expected: pass. Manual end-to-end check: Olivia picks up Alice's claim and requests info, Alice's bell shows it within 15 s, Alice responds, Olivia settles, and the liability total drops.
- [ ] **Step 5:** Add a journal entry, then commit: `git commit -m "feat(web): officer queue, decisions, workload and liability dashboard, notifications"`

---

### Task 15: Submission documentation (≈30 min, P0-docs, never cut)

**Files:**
- Create/complete: `README.md`, `docs/ARCHITECTURE.md`, `docs/API.md`, `docs/DECISIONS.md`, `docs/AI-JOURNAL.md`
- Create: `docs/WALKTHROUGH.md` (talk track for the 30–60 min session)

**Content each file must contain:**
- **README.md:** prerequisites (.NET 10 SDK, Node 20.19+, optional Docker). Run commands: `dotnet run --project backend/src/Claims.Api`, then `cd frontend && npm i && npx ng serve`, then open `http://localhost:4200`. The demo users. Service Bus mode (`docker compose up -d` for the emulator + `--environment ServiceBus`, or a real namespace via `Messaging__ServiceBus__ConnectionString`). Tests (`dotnet test backend/Claims.slnx`, `npx ng test --watch=false`). An honest "what's verified / not verified" list, including the Service Bus end-to-end status from Task 10.
- **ARCHITECTURE.md:** Mermaid diagrams:
  - (1) Context/container: Angular SPA → REST → Claims API → SQLite, Claims API → outbox → Service Bus topic → per-consumer subscriptions → consumers
  - (2) Claim state machine (`stateDiagram-v2` matching Assumption 4)
  - (3) Sequence: submit → outbox → Service Bus → triage → ClaimTriaged → notification → SPA poll
  - (4) ER diagram of the entities in Tasks 2–3
  - It also has the REST-vs-messaging table: what is sync and why (commands that need immediate validation, queries), and what is async and why (triage, notifications, and future integrations: payments, fraud scoring, BI). It explains why the outbox exists (it avoids dual writes) and why a modular monolith rather than microservices (team size and time box; the feature folders and event seams are where a future split would go).
- **API.md:** an endpoint table (method, path, role, success code, error codes) generated from the Task 4–9 Interfaces, a link to `docs/openapi.json` and `/scalar/v1`, the error model, and the event catalogue (event type, key, payload fields, producers, consumers).
- **DECISIONS.md:** Assumptions plus ADR-style entries: SQLite vs Postgres, minor-unit money, EnsureCreated vs migrations, demo JWT, polling vs SSE, InMemory transport fallback, **Azure Service Bus vs Kafka** (Assumption 13: sessions vs partitions for ordering, subscriptions vs consumer groups, built-in DLQ and duplicate detection vs replay and retention, and how to switch back), idempotent consumers, 404-not-403 for ownership, and **where rules live**: the boundary test from Global Constraints, and why there are thin endpoints plus a rich domain rather than CQRS handlers. Also add **Clean Architecture, lite**:
  - **Context:** a modular monolith in a 2–3 h time box.
  - **Options:** (a) the two current projects with no enforcement, (b) a lite version with a test-enforced dependency rule and an `Infrastructure/` folder, (c) full four-project Clean Architecture with repositories.
  - **Decision:** (b).
  - **Consequences:** the domain stays isolated and testable without spending time on layer plumbing. The cost is that slices depend on EF directly.
  - **Revisit when:** a second host process (a Service Bus worker) needs the use cases. Then extract a `Claims.Application` project shared by the Api and the worker, and move `Infrastructure/` into a `Claims.Infrastructure` project.
  - Also add a matching layer view to the ARCHITECTURE.md container diagram.
- **AI-JOURNAL.md:** one entry per task (written during the task, not reconstructed), with a final "overrides summary" section listing the top AI suggestions that were challenged.
- **WALKTHROUGH.md:** a demo script that follows the Task 14 end-to-end flow, the trade-offs to discuss, and future improvements (real IdP, Postgres + migrations, SSE/SignalR push, reassignment and manager role, FX/multi-currency, Testcontainers Service Bus emulator tests, managed identity instead of connection strings, splitting the Notifications service out along the existing event seam, document virus scanning, blob storage).

- [ ] **Step 1:** Write the files above.
- [ ] **Step 2:** Verify the docs against reality. From a clean clone, run `dotnet test backend/Claims.slnx` (all pass), `cd frontend && npx ng test --watch=false && npx ng build` (pass), and follow the README run steps literally. Every command in the README must work as written.
- [ ] **Step 3:** Commit: `git commit -m "docs: architecture, API, decisions, walkthrough, AI journal"`
- [ ] **Step 4:** Build the submission ZIP (Brief.docx asks for a ZIP of the Markdown plus supporting docs): run `git archive --format=zip -o ../claims-submission.zip HEAD`, which includes the source and `docs/`.
