# ADR-004: Module Boundaries

Status: Accepted as a Phase 1 assumption

The modules are Accounts (Identity and Wallet), BillerCatalog, PaymentProcessing (including the separate refund-request workflow), BillerIntegration, FeesAndCommissions, FraudChecks, Notifications, Reconciliation, and Audit. Accounts groups identity and wallet because they share account ownership and the brief describes their joint scope. Audit is its own module because FR-25 is a distinct compliance responsibility. Revisit boundaries when detailed implementation exposes a strong reason; do not introduce broad shared domain abstractions.
