# API

REST/JSON over HTTP at `http://localhost:5080` (the Angular dev server proxies `/api` to it).

- Machine-readable contract: [`docs/openapi.json`](openapi.json), regenerated on every API build (OpenAPI 3, generated from the endpoint metadata, so it cannot drift from the code). The Angular app generates its types from it (`cd frontend; npm run gen:api`).
- Interactive reference when the API is running: `http://localhost:5080/scalar/v1` (document at `/openapi/v1.json`).
- Auth: `POST /api/auth/login` returns a JWT; send it as `Authorization: Bearer <token>`. Roles: `Claimant`, `ClaimsOfficer`.
- Enums are JSON strings (integers are rejected with 400). Money is a JSON number in GBP with at most 2 decimal places (internally pence as `long`); more decimals are rejected with 400. Dates are ISO 8601.

## Endpoints

Every endpoint except login and health also returns **401** without a valid token. **403** is returned when the role is wrong. "Claimant" means the caller must own the claim; other claimants' claims return **404**, not 403.

| Method | Path | Role | Success | Error codes | Purpose |
|---|---|---|---|---|---|
| GET | `/health` | anonymous | 200 | none | Liveness |
| POST | `/api/auth/login` | anonymous | 200 | 401 | Demo login by email, returns token and user |
| GET | `/api/me` | any | 200 | 401 | Current user |
| POST | `/api/claims` | Claimant | 201 (Location header) | 400, 401, 403 | Submit a claim. Priority is `Unassessed` until async triage runs |
| GET | `/api/claims/mine` | Claimant | 200 | 401, 403 | The caller's claims, newest first. `reserve` is always `null` for claimants |
| GET | `/api/claims/{id}` | any | 200 | 401, 404 | Claim detail with information requests, documents and timeline. Claimant: own claims only, with `reserve` null, no `ReserveAdjusted` entries and `ClaimTriaged` shown as "Claim assessed". Officer: any claim, full internal view |
| POST | `/api/claims/{id}/information-requests/{requestId}/response` | Claimant | 200 | 400, 401, 403, 404, 409 | Answer an open information request. When none remain open the claim returns to `UnderReview` |
| GET | `/api/claims` | ClaimsOfficer | 200 | 400, 401, 403 | Queue, High priority first then oldest first. Query: `status`, `market`, `type`, `priority`, `assigned` (`me`, `unassigned`, `any`), `open` (`true`: exclude Settled and Rejected; the SPA's Mine tab sends it), `page`, `pageSize` (1 to 100, default 20) |
| POST | `/api/claims/{id}/pickup` | ClaimsOfficer | 200 | 400, 401, 403, 404, 409 | Assign an unassigned `Submitted` claim to the caller. Two parallel pickups: one 200, one 409 |
| POST | `/api/claims/{id}/information-requests` | ClaimsOfficer | 201 | 400, 401, 403, 404, 409 | Ask the claimant a question (assigned officer only) |
| PUT | `/api/claims/{id}/reserve` | ClaimsOfficer | 200 | 400, 401, 403, 404, 409 | Set the reserve (estimated liability). Zero is allowed, negative is not |
| POST | `/api/claims/{id}/settle` | ClaimsOfficer | 200 | 400, 401, 403, 404, 409 | Settle for `0 < amount <= claimed`. Only from `UnderReview` |
| POST | `/api/claims/{id}/reject` | ClaimsOfficer | 200 | 400, 401, 403, 404, 409 | Reject with a required reason. Unanswered information requests are cancelled (`cancelledAt` set) |
| POST | `/api/claims/{id}/documents` | any (owner or officer) | 201 | 400, 401, 404, 409 | Multipart upload, field `file`. PDF, JPEG or PNG, at most 10 MB, content checked against magic bytes. 409 if the claim is closed |
| GET | `/api/claims/{id}/documents/{documentId}` | any (owner or officer) | 200 (file) | 401, 404 | Download |
| GET | `/api/workload/me` | ClaimsOfficer | 200 | 401, 403 | The caller's open, under-review, information-requested and over-SLA counts, oldest open age, closed in 30 days, average days to close |
| GET | `/api/workload/team` | ClaimsOfficer | 200 | 401, 403 | Unassigned count and oldest age, plus per-officer open, over-SLA and closed-in-30-days |
| GET | `/api/liability/summary` | ClaimsOfficer | 200 | 401, 403 | Open claims, outstanding reserve and claimed totals, breakdowns by market, type and status, settled in the last 30 days |
| GET | `/api/notifications` | any | 200 | 401 | Caller's latest 50 notifications, newest first. Query `unreadOnly=true` |
| POST | `/api/notifications/{id}/read` | any | 204 | 401, 404 | Mark one of the caller's notifications read |

Notes:
- The claimant 403s on the claimant-only routes apply to officers and vice versa.
- A 400 can also come from a malformed body, an unknown enum string or a numeric enum. The queue returns 400 for an unknown `assigned` value, which `openapi.json` does not declare (a known contract gap).
- Document and notification ownership: someone else's resource is reported as 404.

### Example payloads

Submit (motor):

```json
{ "type": "Motor", "market": "UK", "policyNumber": "POL-UK-100", "incidentDate": "2026-12-01",
  "description": "Rear-ended at lights", "claimedAmount": 4200.50,
  "motor": { "vehicleRegistration": "AB12 XYZ", "thirdPartyInvolved": true }, "property": null }
```

Property claims send `property: { "propertyAddress": "...", "damageType": "Fire|Flood|Theft|Storm|Other" }` and `motor: null`. Exactly one of the two is required, matching `type`.

Other bodies: `{ "response": "..." }` (respond), `{ "question": "..." }` (request information), `{ "amount": 1000.00 }` (reserve), `{ "amount": 800.00, "notes": "..." }` (settle), `{ "reason": "..." }` (reject).

Claim detail: `{ summary: { id, reference, type, market, status, priority, claimedAmount, reserve (null for claimants), assignedOfficerId, assignedOfficerName, submittedAt, ageDays (stops at closure) }, policyNumber, incidentDate, description, motor, property, settledAmount, decisionNotes, informationRequests[] ({ id, question, requestedAt, response, respondedAt, cancelledAt }), documents[], timeline[] }`. A request is open while both `response` and `cancelledAt` are null. Money in timeline summaries is formatted en-GB, e.g. "Claim settled for £1,650.00". The queue returns `{ items[], page, pageSize, total }` of summaries.

## Error model

Errors are RFC 7807 problem details (`application/problem+json`), produced in one place (`DomainExceptionHandler`):

```json
{ "status": 409, "title": "A claim can only be settled while UnderReview (currently InformationRequested)." }
```

| Status | Meaning | Source |
|---|---|---|
| 400 | Validation failure: missing text, amount not greater than zero or with more than 2 decimals, future incident date, wrong motor/property details, unsupported file, bad enum, unreadable body | `ClaimValidationException`, bad request |
| 401 | No or invalid token, expired token, unknown login email | JWT middleware, login |
| 403 | Authenticated but wrong role | Authorization policy |
| 404 | Not found, or not yours (existence is never leaked) | `NotFoundException` |
| 409 | Illegal state transition, not the assigned officer, closed claim, or a concurrency conflict that survived the single retry | `InvalidClaimTransitionException`, `DbUpdateConcurrencyException` |

The `title` is a user-readable message; the Angular app shows it as-is and re-reads the claim after a 409. The JWT bearer 401 challenge itself has an empty body.

## Event catalogue

Domain events are raised by `Claim` methods, written to the outbox and the timeline in the same transaction as the state change, and published later by `OutboxDispatcherService`. Envelope (`EventEnvelope`): `EventId` (outbox row id), `EventType`, `ClaimId`, `OccurredAt`, `Payload` (JSON; enums as strings).

Broker mapping on Azure Service Bus: topic `claim-events`; `MessageId` = `EventId` (duplicate detection), `SessionId` = `ClaimId` (all events of a claim are processed in order), `Subject` = `EventType` (subscription filters), body = the JSON envelope. The key in the table below is therefore always the claim id.

| Event type | Raised by | Payload fields (besides the envelope) | Consumers (subscription) |
|---|---|---|---|
| `ClaimSubmitted` | `Claim.Submit` | `claimantId`, `reference` | triage handler (`triage`) |
| `ClaimTriaged` | `Claim.ApplyTriage` (by the triage handler) | `priority`, `reserveMinor` | none yet (timeline only). Natural feed for reporting |
| `ClaimAssigned` | `Claim.PickUp` | `officerId`, `claimantId`, `reference` | notifications: tells the claimant the claim is being reviewed |
| `InformationRequested` | `Claim.RequestInformation` | `requestId`, `claimantId`, `reference`, `question` | notifications: tells the claimant more information is needed |
| `InformationProvided` | `Claim.ProvideInformation` | `requestId`, `officerId`, `reference` | notifications: tells the requesting officer the claimant responded |
| `ReserveAdjusted` | `Claim.AdjustReserve` | `oldMinor`, `newMinor` | none yet (timeline only) |
| `ClaimSettled` | `Claim.Settle` | `claimantId`, `reference`, `amountMinor` | notifications: tells the claimant the settled amount. Future: payments |
| `ClaimRejected` | `Claim.Reject` | `claimantId`, `reference`, `reason` | notifications: tells the claimant the reason |
| `DocumentUploaded` | `Claim.RecordDocument` | `documentId`, `fileName`, `uploadedBy` | none yet (timeline only) |

Every payload also carries `claimId` and `occurredAt`. Amounts in payloads are minor units (pence). The notifiable events carry the claim `reference` and the recipient (event-carried state), so the notification consumer needs nothing but the payload and never reads the claims table.

Subscription filters in `servicebus-emulator/Config.json`: `triage` receives only `ClaimSubmitted`; `notifications` receives `ClaimAssigned`, `InformationRequested`, `InformationProvided`, `ClaimSettled`, `ClaimRejected`. Both use sessions. Handlers additionally check `CanHandle(eventType)`, so the in-memory transport (which has no filters) behaves the same.

Delivery guarantees: at-least-once from the outbox, effectively-once side effects via the `(EventId, handler)` marker in `ProcessedMessage`. Ordering: the relay publishes in global `OccurredAt` order, then by row `Id` (a random GUID, so it only separates identical timestamps and is not causal); commands read the clock on every retry attempt, so a claim's events are stamped in commit order. On Service Bus one session per claim keeps that order through delivery. Known limitation (DECISIONS ADR 11): a row that fails to publish stops the batch, so it blocks every claim's later events, not only its own claim's, until it succeeds. Per-claim blocking and parking of failing rows are future work.
