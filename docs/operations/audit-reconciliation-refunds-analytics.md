# Audit, Reconciliation, Refunds, and Analytics

## Settlement reconciliation

`POST /admin/reconciliation/reports` accepts `BillerServiceId`, `SettlementDate`, `FileName`, and `CsvContent`. CSV must use this header and amount format:

```csv
ExternalPaymentReference,Amount
PAY-abc123,152.50
```

The response persists a report with matched counts, settled volume, and discrepancies. A settlement reference missing from PayLink, a non-completed internal payment, a duplicate settlement reference, or an amount mismatch is marked `RequiresSupportReview`. Retrieve the saved result with `GET /admin/reconciliation/reports/{id}`. Both routes require the `Admin` role.

## Refund requests

- `POST /payments/{reference}/refund-requests` requires the owning `Customer` and a request body with `Amount` and `DisputeReason`.
- `GET /support/refund-requests` lists pending requests for `SupportEmployee`.
- `POST /support/refund-requests/{id}/approve` accepts a documented `Rationale` from `SupportEmployee`.

Only completed payments may be disputed, and the request cannot exceed the original total. The original payment remains `Completed`. A unique payment reference allows one refund request per payment; the wallet credit is idempotent on the refund request ID. Refund approval emits the existing notification event flow when the notifications worker is enabled.

## Financial analytics

`GET /admin/analytics/financial?from=YYYY-MM-DD&to=YYYY-MM-DD` returns completed payment count, gross total volume, fee revenue, credited agent commissions, aggregate failure rate, and per-biller failures grouped by timeout/refusal/format reason when the recorded failure reason supports that category. The endpoint requires the `Admin` role.

## Audit storage

Audit entries are stored append-only in `audit.audit_entries`. SQL Server migration creates a trigger that rejects updates and deletes. Wallet top-ups, holds, captures, releases, agent commission credits, and refund credits write the audit row using the same SQL transaction as the ledger change, including before and after balance details. Administrative service actions continue to use `IAuditLogger`.

Run the API with `Database:MigrateOnStartup=true` (or the documented migration workflow) before using these endpoints so the new tables and trigger are applied.
