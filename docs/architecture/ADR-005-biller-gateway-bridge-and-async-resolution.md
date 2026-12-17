# ADR-005: Biller Gateway Bridge and Asynchronous Resolution

Status: Accepted

## Context
`PaymentProcessing.Application` already references `BillerIntegration.Application` and defines the cross-module `IBillerGateway` port (`BillerOutcome`: `Success`, `Refused`, `Timeout`). Meanwhile, `BillerIntegration` owns heterogeneous `IBillerAdapter` implementations (ElectroCo REST, AquaCo SOAP/XML, TopUpNet async REST+callback), `BillerCatalog` owns `BillerServiceId`-to-`BillerCode` lookup, and timed-out or async biller calls settle later via `1 / 5 / 15` minute retries or webhooks.

## Decision
1. Place the payment-processing bridge (`BillerGatewayAdapter : IBillerGateway` and `PaymentResolutionGateway : IPaymentResolutionGateway`) in the `PayLink.Api` composition root (which references both `PaymentProcessing` and `BillerIntegration`), keeping `IBillerAdapter` and the adapter factory internal to `BillerIntegration` and gated behind `BillerIntegration:UseLiveAdapters`.
2. Add asynchronous/resolution contracts in `PaymentProcessing` and `BillerIntegration`: `BillerOutcome.Accepted` (leaving payments in `SentToBiller` with funds held until callback), optional `CustomerInput` on `BillerPaymentRequest`, and `ResolveBillerOutcomeAsync(reference, outcome, reason)` covering both `SentToBiller` and `Unknown` states with idempotent terminal no-ops.
3. Persist `BillerCallback` deduplication (`(BillerCode, ExternalEventId)`) and `BillerRetryJob` schedules in the `billerintegration` schema using `CancellationToken.None` when the payment call's 10-second `CancellationToken` cancels on timeout.

## Considered Options
- **Put `IBillerAdapter` and `BillerGatewayAdapter` directly in `BillerIntegration.Application` or `BillerIntegration.Infrastructure`:** Rejected because `PaymentProcessing.Application` already references `BillerIntegration.Application`, which would introduce a circular project dependency or couple `BillerIntegration.Infrastructure` directly to `PaymentProcessing` internals instead of composing them in `PayLink.Api`.
- **Treat TopUpNet's synchronous `202 Accepted` as `BillerOutcome.Timeout` (`Unknown`):** Rejected because async acceptance is normal behavior for TopUpNet (`SentToBiller` awaiting callback), whereas `Unknown` triggers `1 / 5 / 15` minute failure recovery retries.

## Consequences
- `BillerIntegration.Application` remains dependency-free of `PaymentProcessing.Application`.
- Adding or changing a biller protocol (such as ElectroCo v2) remains confined to `BillerIntegration` and configuration.
- `BillerIntegration` depends on a small `IPaymentResolutionGateway` seam that bridges directly to `PaymentProcessing` once `ResolveBillerOutcomeAsync` is exposed.
