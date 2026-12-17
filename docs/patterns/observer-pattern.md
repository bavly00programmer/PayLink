# Pattern note: Observer (payment outcome notifications)

**Module:** Notifications, subscribing to Payment Processing events (Member 4)

## 1. Problem

When a payment reaches `Completed` or `Failed`, the customer must be notified across SMS, Email, and Push channels (FR-22) with channel-specific templates and 1+3 retry semantics (Hard Case #5). Payment Processing must not depend on Notifications or block payment completion on external SMS/Email/Push I/O (ADR-006).

## 2. Before (naive approach, illustrative, never committed)

```csharp
// Inside PaymentService.CompleteAsync(...)
await _smsClient.SendAsync(customerPhone, "Payment succeeded");
await _emailClient.SendAsync(customerEmail, "Payment succeeded");
await _pushClient.SendAsync(deviceToken, "Payment succeeded");
```

Problems: couples Payment Processing to Notifications, slows down `POST /payments`, and loses or fails payments if an SMS/Email gateway is down.

## 3. AI prompt used (summary)

"Implement `PaymentNotificationObserver` as a hosted background service subscribing to `PaymentCompletedIntegrationEvent` and `PaymentFailedIntegrationEvent` on `InProcessEventBus`. Persist `Pending` notifications, enqueue them to an in-memory dispatch channel, and dispatch concurrently per channel without blocking the bus loop."

## 4. Critique of the AI output

| AI suggestion | My decision |
|---|---|
| Register `InProcessEventBus` subscriptions inside `BackgroundService.ExecuteAsync` | **Fixed.** .NET 10 schedules `ExecuteAsync` asynchronously, causing events published right after startup to be missed; moved registration to `StartAsync`. |
| Await `INotificationChannelSender.SendAsync` sequentially in a `SingleReader` loop | **Fixed.** A slow SMS sender caused head-of-line blocking for Email/Push; dispatch now runs concurrently per notification. |
| Leave `Pending` rows in the DB on crash between insert and channel enqueue | **Fixed.** Added a startup sweep in `PaymentNotificationObserver` to re-enqueue persisted `Pending` rows. |

## 5. Final design

`PaymentProcessing` publishes integration events (`PaymentCompletedIntegrationEvent`, `PaymentFailedIntegrationEvent`) via `IIntegrationEventPublisher` to the multi-subscriber `InProcessEventBus`. `PaymentNotificationObserver` subscribes at startup, creates `Pending` `Notification` rows via `NotificationEventService`, and enqueues IDs into `NotificationDispatchQueue` for `NotificationDispatcher` to send concurrently without blocking the event bus or payment transactions.

## 6. Where it lives

| Concern | Path |
|---|---|
| Integration events & bus | `src/BuildingBlocks/PayLink.BuildingBlocks.Contracts/Contracts.cs`, `src/BuildingBlocks/PayLink.BuildingBlocks.InProcess/InProcessEventBus.cs` |
| Observer hosted service | `src/Modules/Notifications/PayLink.Modules.Notifications.Infrastructure/Notifications/PaymentNotificationObserver.cs` |
| Event-to-notification service | `src/Modules/Notifications/PayLink.Modules.Notifications.Infrastructure/Notifications/NotificationEventService.cs` |
| Concurrent dispatcher & queue | `src/Modules/Notifications/PayLink.Modules.Notifications.Infrastructure/Notifications/NotificationDispatcher.cs`, `NotificationDispatchQueue.cs` |
| Tests | `tests/PayLink.Tests/Api/PaymentNotificationEndpointTests.cs`, `tests/PayLink.Tests/Notifications/*` |
