# PayLink: AI Prompt Log (Phase 2, Biller Catalog, Biller Integration & Notifications, Member 4)

Same schema as the Phase 1 log (`prompt-log.md`). Prompts are summarised in the Role / Context / Constraints / Output Format shape, with rejected or fixed AI suggestions documented below.

| Date | Author | Stage | Tool and Model | Prompt | Summary of Answer | Verdict (accepted, fixed, rejected) and why |
|---|---|---|---|---|---|---|
| 2026-12-17 | Member 4 | Biller Catalog (CRUD & Seeding) | Gemini / Claude | Implement `Biller`, `BillerService`, `RequiredInputField`, admin CRUD endpoints, discovery endpoints, and startup seeding with audit logging; tests first. | Generated domain entities, EF Core persistence, admin/discovery endpoints, and `IAuditLogger` integration. | **Fixed:** AI initially exposed inactive services on customer discovery and lacked `MinAmount <= MaxAmount` domain invariants; added domain validation and active-only filtering in `EfBillerCatalogReader`. |
| 2026-12-17 | Member 4 | Biller Integration (Adapters & Factory) | Gemini / Claude | Implement `IBillerAdapter`, `BillerAdapterFactory`, `ElectroCoV1Adapter`, `AquaCoAdapter` (SOAP/XML), `TopUpNetAdapter` (async 202), and `BillerGatewayAdapter` bridge. | Generated adapters, XML/JSON serialization, and factory using `IEnumerable<IBillerAdapter>`. | **Fixed:** AI mapped `HttpRequestException` (unreachable host) to `Timeout` and proposed keyed DI services; fixed unreachable hosts to `Refused` (`BILLER_UNREACHABLE`) and kept plain `IEnumerable<IBillerAdapter>` injection. |
| 2026-12-17 | Member 4 | Biller Integration (Retries & Callbacks) | Gemini / Claude | Implement idempotent `BillerCallbackService` (Hard Case #6) and `QueryBillerStatusCommand` + `BillerRetryWorker` (1 / 5 / 15 min backoff, Hard Case #2). | Generated callback deduplication by `(BillerCode, ExternalEventId)`, HMAC signature verification, and retry worker. | **Rejected, then fixed:** AI auto-refunded `Unknown` payments after 3 failed retries. Brief Section 2.5/2.7 forbids auto-refunding `Unknown`; changed exhaustion to keep `Unknown` and hold intact. |
| 2026-12-17 | Member 4 | Notifications (Observer & Retry) | Gemini / Claude | Implement `PaymentNotificationObserver`, FR-22 templates, concurrent dispatch, and 1+3 retry worker with outage isolation (Hard Case #5). | Generated observer, `Notification` domain entity, `NotificationDispatcher`, and `NotificationRetryWorker`. | **Fixed:** AI registered the event bus subscription inside `ExecuteAsync` (losing early startup events) and dispatched sequentially (head-of-line blocking); moved subscription to `StartAsync`, added startup sweep for stranded `Pending` rows, and dispatched concurrently per notification. |
| 2026-12-17 | Member 4 | ElectroCo v2 Change Request (NFR-4) | Gemini / Claude | Replace `ElectroCoV1Adapter` with `ElectroCoV2Adapter` (`/api/v2/*`, HMAC-SHA256 signature, `IBillerPaymentStatusReader`) without modifying `PaymentProcessing` or `BillerCatalog`. | Added `ElectroCoV2Adapter`, v2 mock routes, and updated DI registration in `DependencyInjection.cs`. | **Accepted:** Cleanly isolated change request; verified inquiry, payment, and status query without touching Payment Processing or Biller Catalog. |
| 2026-12-17 | Member 4 | Hard Case #8 & Coverage | Gemini / Claude | Add an automated Hard Case #8 test onboarding a new biller via catalog + isolated adapter without modifying existing modules, and verify >= 70% domain coverage. | Added `HardCase8ExtensibilityTests` registering `GasCoAdapter` via DI and onboarding `GASCO` via `/admin/billers`. | **Accepted:** Inquiry and payment completed end-to-end; domain line coverage was 92.91% (`BillerCatalog.Domain`), 91.66% (`BillerIntegration.Domain`), and 90.90% (`Notifications.Domain`). |

---

## Detailed Structured Prompts & Critique

### Entry A: Biller Integration Adapters & Anti-Corruption Bridge
* **Author:** Member 4
* **Date:** 2026-12-17
* **Stage:** Biller Integration (Adapters, Factory & Bridge)

#### Structured Prompt:
```text
ROLE:
Act as a Senior .NET Modular Monolith Engineer implementing external biller integrations.

CONTEXT:
PayLink uses a modular monolith (.NET 10) with strict module boundaries (ADR-004, ADR-005).
PaymentProcessing depends on IBillerGateway; BillerIntegration provides IBillerAdapter,
IBillerAdapterFactory, and protocol-specific adapters (ElectroCo JSON, AquaCo SOAP/XML, TopUpNet async).

CONSTRAINTS:
- PaymentProcessing must never reference BillerIntegration assemblies directly.
- Map connection/DNS failures to BillerOutcome.Refused (BILLER_UNREACHABLE), not Timeout.
- Only TaskCanceledException / OperationCanceledException (timeout) maps to BillerOutcome.Timeout.
- Resolve adapters case-insensitively via IEnumerable<IBillerAdapter> in BillerAdapterFactory.

OUTPUT FORMAT:
Provide IBillerAdapter implementations, BillerAdapterFactory, BillerGatewayAdapter in PayLink.Api,
and unit/endpoint tests written TDD-first.
```

#### Rejected / Fixed AI Suggestions:
* **Unreachable host mapped to `Timeout`:** The AI caught `HttpRequestException` and returned `BillerOutcome.Timeout`, which would trigger unnecessary `Unknown` holds and retry jobs when a biller endpoint is simply down or unreachable. Fixed to return `BillerOutcome.Refused` with `BILLER_UNREACHABLE`.
* **Direct module reference:** The AI initially injected `IBillerAdapterFactory` into `PaymentProcessing.Application`. Rejected per ADR-004/ADR-005; kept the `BillerGatewayAdapter` anti-corruption bridge in `PayLink.Api`.

---

### Entry B: Unknown Payment Retry Worker (Command Pattern)
* **Author:** Member 4
* **Date:** 2026-12-17
* **Stage:** Biller Integration (Retries)

#### Structured Prompt:
```text
ROLE:
Act as a Senior Backend Engineer implementing resilient payment reconciliation.

CONTEXT:
Payments that time out enter Unknown and keep their funds hold (Hard Case #2).
BillerIntegration must schedule durable retries at 1, 5, and 15 minutes using the Command pattern
(IBillerRetryCommand / QueryBillerStatusCommand) and resolve outcomes via IPaymentResolutionGateway.

CONSTRAINTS:
- Never auto-refund an Unknown payment when retries are exhausted (Brief Section 2.5 / 2.7).
- Persist BillerRetryJob rows in BillerIntegrationDbContext so restarts do not lose scheduled retries.
- Return Timeout (STATUS_QUERY_UNSUPPORTED) if a biller has no IBillerPaymentStatusReader.

OUTPUT FORMAT:
BillerRetryJob domain entity, QueryBillerStatusCommand, BillerRetryProcessor, BillerRetryWorker, and tests.
```

#### Rejected / Fixed AI Suggestions:
* **Auto-refund on retry exhaustion:** The AI's initial `BillerRetryProcessor` resolved the payment as `Failed` (releasing the hold) after 3 failed status queries. Rejected because Brief Section 2.5/2.7 explicitly prohibits auto-refunding `Unknown` payments; fixed to mark the job `Exhausted` while leaving the payment `Unknown`.

---

### Entry C: Notifications Observer & 1+3 Retry Outage Isolation (Hard Case #5)
* **Author:** Member 4
* **Date:** 2026-12-17
* **Stage:** Notifications

#### Structured Prompt:
```text
ROLE:
Act as a Senior .NET Engineer implementing event-driven notifications.

CONTEXT:
Notifications subscribes to PaymentCompletedIntegrationEvent and PaymentFailedIntegrationEvent
from InProcessEventBus (ADR-006), renders FR-22 templates (with explicit release wording for Failed),
and retries transient channel failures 3 times (1 initial + 3 retries) without cross-channel blocking.

CONSTRAINTS:
- Register InProcessEventBus subscriptions in StartAsync, not ExecuteAsync, so startup events are never lost.
- Dispatch notifications concurrently so a slow SMS channel does not block Email or Push.
- Mark exhausted notifications as Undelivered (never Failed, per GLOSSARY.md).

OUTPUT FORMAT:
Notification domain entity, NotificationTemplates, PaymentNotificationObserver,
NotificationDispatcher, NotificationRetryWorker, and Hard Case #5 outage-isolation tests.
```

#### Rejected / Fixed AI Suggestions:
* **Subscription inside `ExecuteAsync`:** Caused missed events immediately after host startup in .NET 10; fixed by overriding `StartAsync` for synchronous bus registration plus a startup sweep for stranded `Pending` rows.
* **Sequential `SingleReader` dispatch:** Caused head-of-line blocking when one channel was slow; fixed to dispatch concurrently per notification.
