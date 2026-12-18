# Architecture Overview

## Selected structure

PayLink is a modular monolith. Each business module has its own Domain, Application, and Infrastructure projects. There is exactly one host: `src/PayLink.Api`. API references module projects for composition and endpoint exposure; modules do not create API hosts.

## Modules

Accounts (Identity and Wallet), BillerCatalog, PaymentProcessing (including refund requests), BillerIntegration, FeesAndCommissions, FraudChecks, Notifications, Reconciliation, and Audit. Accounts combines identity and wallet ownership; this is a documented Phase 1 grouping assumption based on the brief's account and wallet scope. Audit is separate because FR-25 and the existing domain model define a distinct audit concern.

## Project dependency diagram

```mermaid
graph TD
  API[PayLink.Api - single composition root]
  BB[BuildingBlocks.Contracts]
  BUS[BuildingBlocks.InProcess]
  API --> BUS
  BUS --> BB
  API --> A1[Accounts.Application]
  API --> A2[Accounts.Infrastructure]
  API --> B1[BillerCatalog.Application]
  API --> B2[BillerCatalog.Infrastructure]
  API --> P1[PaymentProcessing.Application]
  API --> P2[PaymentProcessing.Infrastructure]
  API --> BI1[BillerIntegration.Application]
  API --> BI2[BillerIntegration.Infrastructure]
  API --> F1[FeesAndCommissions.Application]
  API --> F2[FeesAndCommissions.Infrastructure]
  API --> R1[FraudChecks.Application]
  API --> R2[FraudChecks.Infrastructure]
  API --> N1[Notifications.Application]
  API --> N2[Notifications.Infrastructure]
  API --> RC1[Reconciliation.Application]
  API --> RC2[Reconciliation.Infrastructure]
  API --> AU1[Audit.Application]
  API --> AU2[Audit.Infrastructure]
  A1 --> AD[Accounts.Domain]
  A2 --> A1
  A2 --> AD
  P1 --> A1
  P1 --> B1
  P1 --> F1
  P1 --> R1
  P1 --> BI1
  N1 --> P1
  RC1 --> P1
  RC1 --> BI1
  A1 --> BB
  B1 --> BB
  P1 --> BB
  BI1 --> BB
  F1 --> BB
  R1 --> BB
  N1 --> BB
  RC1 --> BB
  AU1 --> BB
```

The remaining modules follow the same per-module rule: `Application -> own Domain`; `Infrastructure -> own Application + own Domain`. Cross-module dependencies are limited to public Application contracts and events. API wires each module through its `AddXModule` composition method.

## Data ownership

One SQL Server database is used initially. Each module owns its `DbContext`, schema, EF migrations, and tables. No module may use another module's context, repositories, internal entities, or infrastructure implementation. Cross-module references are identifiers or public contracts, not cross-schema EF navigation/FKs by default.

## Operational workflows

The Audit module persists append-only entries and SQL Server rejects audit updates/deletes. Wallet ledger writes add their audit record in the same SQL transaction. Reconciliation stores settlement reports and discrepancies, refund requests remain separate from the original payment lifecycle, and the API exposes administrator analytics. Endpoint contracts and the required settlement CSV format are documented in [`docs/operations/audit-reconciliation-refunds-analytics.md`](../operations/audit-reconciliation-refunds-analytics.md).

## Production gaps

The in-process event bus is volatile and does not provide durable delivery or transaction coordination. Notification and other integration events require an outbox and idempotent consumers before production. Secrets are supplied through environment variables or user secrets, never committed.
