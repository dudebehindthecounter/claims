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
