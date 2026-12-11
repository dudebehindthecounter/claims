# Architecture

A modular monolith: one ASP.NET Core host (`Claims.Api`) over a dependency-free domain library (`Claims.Domain`), an Angular single-page app, SQLite for storage and a transactional outbox feeding a message transport (in-memory by default, Azure Service Bus optional).

## 1. Containers

```mermaid
flowchart LR
    subgraph Browser
        SPA["Angular 21 SPA<br/>claimant area + officer area"]
    end
    subgraph Host["Claims.Api (ASP.NET Core, one process)"]
        API["REST endpoints<br/>(thin: load, authorise, one domain call, save)"]
        DOM["Claims.Domain<br/>Claim, TriagePolicy, Money"]
        OUT["OutboxDispatcherService<br/>(background poller)"]
        TX{{"IMessageTransport"}}
        DISP["EventDispatcher<br/>idempotent, per-handler scope"]
        H1["TriageHandler"]
        H2["NotificationHandler"]
        API --> DOM
    end
    DB[("SQLite<br/>claims + outbox + timeline<br/>+ notifications + processed messages")]
    FS[("Document files<br/>local disk")]
    subgraph SB["Azure Service Bus (optional)"]
        T["Topic claim-events<br/>duplicate detection"]
        S1["Subscription triage<br/>sessions"]
        S2["Subscription notifications<br/>sessions"]
        T --> S1
        T --> S2
    end

    SPA -- "REST/JSON + JWT<br/>(/api, proxied in dev)" --> API
    SPA -. "poll 3 s detail / 15 s notifications" .-> API
    API --> DB
    API --> FS
    OUT -- "read unpublished rows" --> DB
    OUT --> TX
    TX -- "InMemory: channel" --> DISP
    TX -- "ServiceBus: publish" --> T
    S1 -- "session processor" --> DISP
    S2 -- "session processor" --> DISP
    DISP --> H1
    DISP --> H2
    H1 --> DB
    H2 --> DB
```

With the in-memory transport the topic and subscriptions collapse into one channel and every handler sees every event it can handle. With Service Bus each subscription is a separate copy of the stream with its own retries and dead-letter queue, and the session processor routes it to exactly one handler (`Messaging:ServiceBus:Subscriptions` maps subscription name to handler name).

## 2. Layers (Clean Architecture, lite)

```mermaid
flowchart TB
    subgraph Api["Claims.Api project"]
        direction TB
        EP["Feature slices<br/>Auth/ Claims/ Documents/ Notifications/ Reporting/ Handlers/ Errors/<br/>endpoints, DTOs, queries, event handlers"]
        INF["Infrastructure/<br/>Persistence (EF Core, SQLite) · Messaging (outbox, transports, dispatcher)<br/>Documents (file storage) · OpenApi"]
    end
    DOM["Claims.Domain project<br/>entities, state machine, TriagePolicy, Money, domain events, exceptions<br/>(references nothing)"]
    EP --> INF
    EP --> DOM
    INF --> DOM
```

- The domain is the inner ring, and that is test-enforced: `Claims.Domain` has no package or project references and its types use no infrastructure namespaces; the two `DependencyRuleTests` fail otherwise. Domain depends on nothing.
- Inside `Claims.Api` the arrows point from the slices to `Infrastructure/`: every slice that touches data imports `Infrastructure.Persistence` (`ClaimsDbContext`), the handlers implement `Infrastructure.Messaging.IEventHandler`, and `Infrastructure/` imports no slice. Infrastructure depends only on the domain. Slices and infrastructure share one project and one `DbContext` by design (ADR 10). No test enforces slice boundaries, so "modules" here are a folder convention, not a rule.
- Feature slices use `ClaimsDbContext` directly as the unit of work and for read queries. There are no repositories and no command/handler layer (see DECISIONS: "Where rules live" and "Clean Architecture, lite").
- Code that talks to the outside world (EF configuration, Service Bus, file storage) is under `Claims.Api/Infrastructure/`. Slices reach it through `IMessageTransport`, `DocumentStorage` and `TimeProvider`.
- Split trigger: a second host process that needs the same use cases (for example moving the Service Bus consumers into a worker). Then extract `Claims.Application` (shared by the API and the worker) and `Claims.Infrastructure`.

Frontend layout (Angular, standalone components, lazy routes): `core/` (typed API services generated from the OpenAPI document, auth interceptor and role guard), `shell/` (toolbar, notification bell, role redirect), `features/claimant/`, `features/officer/`, `features/login/`, `shared/` (status chip, timeline, GBP pipe, money validator, ProblemDetails helper). One codebase serves both roles: `canMatch` role guards on the `claimant` and `officer` lazy route trees, and a redirect at `/` to the user's home.

## 3. Claim state machine

Matches `Claim.cs`. Transitions throw `InvalidClaimTransitionException` (HTTP 409) when attempted from the wrong state or by the wrong officer.

```mermaid
stateDiagram-v2
    [*] --> Submitted : Submit (claimant)
    Submitted --> UnderReview : PickUp (officer, claim unassigned)
    UnderReview --> InformationRequested : RequestInformation (assigned officer)
    InformationRequested --> InformationRequested : RequestInformation (another question)
    InformationRequested --> UnderReview : ProvideInformation (claimant, last open request answered)
    UnderReview --> Settled : Settle (assigned officer, 0 < amount <= claimed)
    UnderReview --> Rejected : Reject (assigned officer, reason required)
    InformationRequested --> Rejected : Reject (assigned officer, reason required)
    Settled --> [*]
    Rejected --> [*]
```

Notes:
- `Settle` is allowed only from `UnderReview`. A claim waiting on the claimant cannot be settled.
- Not state changes but also guarded: `AdjustReserve` (assigned officer, claim open, not negative), `RecordDocument` (claim open), `ApplyTriage` (only while `Unassessed` and open, so late or duplicate triage is a no-op; it sets the reserve only when no officer has set one, tracked explicitly by `ReserveSetByOfficer`, so an officer's deliberate £0 is kept).
- Closing a claim (settle or reject) sets `ClosedAt` and releases the reserve to zero, so outstanding liability only counts open claims.
- Every mutation increments `Version`, which is the optimistic-concurrency token.

## 4. Sequence: submit, outbox, bus, triage, notification, SPA poll

```mermaid
sequenceDiagram
    autonumber
    actor C as Claimant (SPA)
    participant API as Claims.Api
    participant DB as SQLite
    participant OB as OutboxDispatcher
    participant TR as Transport (Service Bus / in-memory)
    participant D as EventDispatcher
    participant TH as TriageHandler
    participant NH as NotificationHandler
    actor O as Officer (SPA)

    C->>API: POST /api/claims
    API->>DB: one SaveChanges: Claim (Unassessed) + outbox row ClaimSubmitted + timeline row
    API-->>C: 201 Created, priority Unassessed
    loop poll every 3 s while Unassessed
        C->>API: GET /api/claims/{id}
    end
    OB->>DB: read unpublished rows, oldest first
    OB->>TR: publish (MessageId=EventId, SessionId=ClaimId, Subject=EventType)
    OB->>DB: mark row published
    TR->>D: deliver to the triage subscription
    D->>TH: handle ClaimSubmitted (skip if already processed)
    TH->>DB: Claim.ApplyTriage (priority, reserve) + ProcessedMessage marker, one SaveChanges
    Note over DB: ApplyTriage raises ClaimTriaged, which becomes a new outbox row and timeline row
    C->>API: GET /api/claims/{id}
    API-->>C: priority High or Normal, reserve set
    O->>API: POST /api/claims/{id}/pickup
    API->>DB: Claim.PickUp + outbox row ClaimAssigned
    OB->>TR: publish ClaimAssigned
    TR->>D: deliver to the notifications subscription
    D->>NH: handle ClaimAssigned
    NH->>DB: Notification row for the claimant + ProcessedMessage marker
    loop poll every 15 s
        C->>API: GET /api/notifications
    end
    API-->>C: "Your claim CLM-... is being reviewed"
```

Failure behaviour: if publishing fails, the outbox row stays unpublished and is retried on the next poll (the batch stops so a later event for a claim never overtakes an earlier one; the stop is global, so a persistently failing row holds back every claim's events until it publishes, a known limitation in ADR 11). If a handler loses an optimistic-concurrency race (a command saved the claim between the handler's load and save) the dispatcher retries it up to 3 times in a fresh scope. With Service Bus, any other handler failure abandons the message, the broker redelivers it, and it dead-letters after 10 deliveries. With the in-memory transport such a failure is logged and the message is dropped (see DECISIONS).

## 5. Data model

Matches `Claims.Domain` (Claim, InformationRequest, User) and `Claims.Api/Infrastructure/Persistence/Entities.cs`. Money columns are `long` minor units (pence); enums are stored as strings; `DateTimeOffset` as binary (sortable in SQLite). `MotorDetails` and `PropertyDetails` are owned types stored as columns on `Claim`. Foreign keys are by id only, with no EF relationship, except `InformationRequest` which is a navigation of `Claim`.

```mermaid
erDiagram
    USER {
        guid Id PK
        string Email "unique"
        string DisplayName
        string Role "Claimant | ClaimsOfficer"
    }
    CLAIM {
        guid Id PK
        string Reference "CLM-XXXXXXXXXXXX, unique"
        guid ClaimantId FK
        string Type "Motor | Property"
        string Market "UK IE FR DE ES NL"
        string PolicyNumber
        date IncidentDate
        string Description
        string Status
        string Priority "Unassessed | Normal | High"
        guid AssignedOfficerId FK "nullable"
        long ClaimedAmountMinor
        long ReserveAmountMinor
        bool ReserveSetByOfficer "true once AdjustReserve ran; triage then keeps the reserve"
        long SettledAmountMinor "nullable"
        string DecisionNotes "nullable"
        datetimeoffset SubmittedAt
        datetimeoffset UpdatedAt
        datetimeoffset ClosedAt "nullable"
        int Version "concurrency token"
        string Motor_VehicleRegistration "owned, motor only"
        bool Motor_ThirdPartyInvolved "owned, motor only"
        string Property_PropertyAddress "owned, property only"
        string Property_DamageType "owned, property only"
    }
    INFORMATION_REQUEST {
        guid Id PK
        guid ClaimId FK
        string Question
        guid RequestedBy FK
        datetimeoffset RequestedAt
        string Response "nullable"
        datetimeoffset RespondedAt "nullable"
        datetimeoffset CancelledAt "nullable, set when the claim closed unanswered"
    }
    CLAIM_DOCUMENT {
        guid Id PK
        guid ClaimId FK
        string FileName
        string ContentType
        long SizeBytes
        string StorageKey
        guid UploadedBy FK
        datetimeoffset UploadedAt
    }
    CLAIM_TIMELINE_ENTRY {
        guid Id PK
        guid ClaimId FK
        string EventType
        string Summary
        datetimeoffset OccurredAt
    }
    OUTBOX_MESSAGE {
        guid Id PK "becomes EventId"
        guid ClaimId
        string EventType
        string Payload "JSON"
        datetimeoffset OccurredAt
        datetimeoffset PublishedAt "nullable"
        int Attempts
    }
    NOTIFICATION {
        guid Id PK
        guid UserId FK
        guid ClaimId FK
        string Message
        datetimeoffset CreatedAt
        datetimeoffset ReadAt "nullable"
    }
    PROCESSED_MESSAGE {
        guid EventId PK
        string Handler PK
        datetimeoffset ProcessedAt
    }

    USER ||--o{ CLAIM : "submits (ClaimantId)"
    USER ||--o{ CLAIM : "works (AssignedOfficerId)"
    CLAIM ||--o{ INFORMATION_REQUEST : has
    CLAIM ||--o{ CLAIM_DOCUMENT : has
    CLAIM ||--o{ CLAIM_TIMELINE_ENTRY : "history"
    CLAIM ||--o{ OUTBOX_MESSAGE : "events"
    USER ||--o{ NOTIFICATION : receives
    CLAIM ||--o{ NOTIFICATION : about
    OUTBOX_MESSAGE ||--o{ PROCESSED_MESSAGE : "handled by (EventId, Handler)"
```

How the model answers the business questions:
- **Workload:** indexes on `(Status, AssignedOfficerId)` and `ClaimantId`. Workload queries count open claims per officer, those over the 14-day SLA, the oldest open and unassigned ages, claims closed in 30 days and average days to close.
- **Liability:** `ReserveAmountMinor` per claim is the estimated exposure, set by triage (unless an officer has already set it) and adjustable by the officer. The liability summary sums reserves of open claims in SQL (exact penny totals), broken down by market, claim type and status, next to the claimed total and the amount settled in the last 30 days. All amounts are GBP, the reporting currency (Assumption 1).

## 6. REST versus messaging

| Concern | Style | Why |
|---|---|---|
| Submit, pickup, request information, respond, reserve, settle, reject, upload | Synchronous REST command | The caller needs an immediate accept or refusal (validation 400, illegal transition 409, not found 404) and the new state. Business rules run in the domain inside the request. |
| Claim list, detail, queue, workload, liability, notifications, document download | Synchronous REST query | Read-your-own-writes and filters or paging per request. Aggregates run in SQL. |
| Triage (priority and initial reserve) | Asynchronous event (`ClaimSubmitted`) | Not needed to accept the claim. In a real insurer it would call rules engines or external scoring, which are slow or flaky. The UI shows "Assessing" until the result arrives. |
| Notifications | Asynchronous event | A side effect that must never fail or slow the command. Each claim event fans out to a separate consumer with its own retries. |
| Future: payments, fraud scoring, BI feeds | Asynchronous events on the same topic | New subscriptions on `claim-events` need no change to the producer. `ClaimSettled` would drive payment, `ClaimSubmitted` fraud scoring, all events a BI sink. |

**Why an outbox.** Writing the database and publishing to a broker are two systems, so a crash between them either loses the event or announces a change that never committed (the dual-write problem). Here the event row is written in the same transaction as the state change (`ClaimsDbContext.SaveChanges` turns domain events into outbox and timeline rows), and a background relay publishes it later. Delivery is at-least-once; consumers record `(EventId, Handler)` in `ProcessedMessage` in the same transaction as their side effect, so redelivery is harmless (effectively-once).

**Why Service Bus, not Kafka.** See DECISIONS, Assumption 13 and the Service Bus ADR: sessions give per-claim ordering, subscriptions give independent consumers, and dead-lettering and duplicate detection are built in. The cost is no long-retention log replay. The transport sits behind `IMessageTransport`.

**Kafka concepts mapped to this design.** The brief's Kafka topic is the Service Bus topic `claim-events`. Each Kafka consumer group becomes a subscription (`triage`, `notifications`): each gets its own copy of every matching event, its own position and its own retries. A subscription's SQL filter on `sys.Label` (= `EventType`) does what a consumer would otherwise do in code by reading and skipping events it does not handle. A partition key of claim id becomes `SessionId = ClaimId`. A session is locked to one receiver at a time and its messages arrive in order, so the per-claim ordering a Kafka partition gives is kept. A session is one claim rather than a hash bucket, so there is no partition count to size and no hot partition, and processing scales by `MaxConcurrentSessions`. Committing an offset becomes settling each message (complete on success, abandon on failure) under a lock. Kafka's retry topic and dead-letter topic become the broker's redelivery and the subscription's built-in dead-letter queue after `MaxDeliveryCount` (10). That path is tested against the emulator by `ServiceBusDeadLetterTests`. Kafka's idempotent producer and consumer-side dedup become topic duplicate detection on `MessageId = EventId` (10-minute window) plus the `ProcessedMessage` marker. Kafka's log retention and replay have no Service Bus equivalent (messages expire after one day). A replay would have to re-publish from the outbox table, which keeps published rows, but there is no tool for that today. Going back to Kafka is covered in DECISIONS, ADR 7 ("How to switch back to Kafka").

**Why a modular monolith, not microservices.** One small team, a 2-3 hour time box, a single consistent data model (liability reports need claims, officers and reserves together) and no independent scaling or deployment need. Splitting now would add network calls, distributed transactions and operational overhead for no benefit. The seams are kept where a split would happen: feature folders by capability, the transport abstraction, and event-carried state on the notifiable events. The notifiable events (`ClaimAssigned`, `InformationRequested`, `InformationProvided`, `ClaimSettled`, `ClaimRejected`) carry the claim reference and the recipient, so `NotificationHandler` builds every message from the envelope payload and never reads the `Claims` table. Its only database use is its own `Notifications` table and the shared `ProcessedMessage` marker, both through the shared `ClaimsDbContext` today, so extracting it still means giving it its own `DbContext` and schema. That makes notifications the first candidate to extract. The triage handler is different: it loads the `Claim` aggregate and calls `ApplyTriage`, because triage mutates the claim. That is correct, since triage is claims behaviour run asynchronously, not a separate module. Honest framing: one bounded context (Claims), with notifications and reporting as downstream consumers and read models in the same process, and documents as a supporting capability.

## 7. Cross-cutting

- **Auth:** demo login issues an HS256 JWT with `sub`, `email`, `name` and `role`. Lifetime is validated against the injected `TimeProvider` and fails closed if `nbf` or `exp` is missing. Policies `Claimant` and `Officer`. The signing key is not committed: it comes from user-secrets or `Jwt__SigningKey`, and startup fails with instructions if it is missing or shorter than 32 bytes.
- **Ownership:** a claimant asking for another claimant's claim, document or notification gets 404, never 403, so existence is not leaked. Officers can see any claim; only the assigned officer can change it (request information, adjust the reserve, settle, reject). Pickup is open to any officer for an unassigned `Submitted` claim, and documents can be uploaded by the owning claimant or any officer while the claim is open. Claimants never see the reserve (summary `reserve` is null, reserve timeline entries are hidden).
- **Concurrency:** `Claim.Version` is a concurrency token. Command endpoints retry once on `DbUpdateConcurrencyException` by reloading and re-running the domain method (`ClaimCommand.ExecuteAsync`), so background triage cannot cause a spurious 409, while a genuine conflict (two parallel pickups) still returns 409.
- **Errors:** RFC 7807 problem details from one exception handler (`DomainExceptionHandler`).
- **Contract:** the OpenAPI document is generated from the endpoint metadata at build time into `docs/openapi.json`; the Angular app generates its types from it (`npm run gen:api`).
