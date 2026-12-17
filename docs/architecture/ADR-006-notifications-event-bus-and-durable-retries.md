# ADR-006: Event-Driven Notifications and Per-Channel Retry Isolation

Status: Accepted

## Context
`PaymentProcessing` cannot synchronously await SMS, push, or email delivery (Hard Case #5 requires payments to complete even when the SMS provider is down), and a single-channel `InProcessEventBus` would either starve competing consumers or block publishers if a reader is slow or stopped. Failed notifications must also support `1 + 3` total delivery attempts (1 initial attempt plus up to 3 retries) with configurable retry delays before being marked `Undelivered` (FR-23).

## Decision
1. Define lean `PaymentCompletedIntegrationEvent` and `PaymentFailedIntegrationEvent` contracts in `PayLink.BuildingBlocks.Contracts`.
2. Upgrade `InProcessEventBus` to multi-subscriber fan-out with synchronous subscription registration on `ReadAllAsync` and automatic cleanup on disposal so multiple modules can consume events concurrently without blocking publishers or dropping startup events; consume those events via a hosted background observer (gated by `Workers:Enabled`), resolving biller display names from `BillerCatalog` and customer contact targets through an `ICustomerContactProvider` port.
3. Persist one `Notification` record per channel (`SMS`, `Push`, and `Email` when available) in the `notifications` schema using `Pending -> Sent | PendingRetry -> Undelivered` (`1 + 3` total attempts: 1 initial attempt plus `RetryCount` up to 3 with configurable retry delays) driven by an asynchronous retry command loop.

## Considered Options
- **Call `Notifications` synchronously from `PaymentService`:** Rejected because provider outages or retries would slow payments below the 100 tx/sec target or risk rolling back completed financial state.
- **Single competing-consumer `Channel<IIntegrationEvent>` on `InProcessEventBus`:** Rejected because multiple modules (e.g., `Notifications` and `Audit`/`Reconciliation`) would steal events from each other and a slow or stopped reader would stall publishers.
- **Store one combined `Notification` row for all channels of a payment:** Rejected because an SMS gateway outage would block or inaccurately mark Push/Email delivery status as `Undelivered`.

## Consequences
- Multiple subscribers receive every published integration event independently without blocking `PaymentProcessing` or losing startup events.
- Individual channel outages isolate cleanly (Hard Case #5) and preserve full per-channel delivery auditability.
- As noted in `ADR-002`, durability across process restarts still requires an outbox/broker upgrade if deployed beyond a single instance.
