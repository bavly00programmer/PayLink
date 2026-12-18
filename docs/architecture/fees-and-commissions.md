# Fees, Promotions, and Agent Commissions

## Fee rules (FR-16)

`FeesAndCommissions.Domain` implements the Strategy Pattern through `IServiceFeeStrategy` and one strategy per category:

- Electricity and Water: fixed 2.50 EGP.
- Mobile top-up: 1.5% with a 1.00 EGP minimum, rounded to two decimal places using midpoint-away-from-zero.
- Internet: 2.00 EGP for bill amounts up to and including 200 EGP; 4.00 EGP above 200 EGP.

`FeesAndCommissionsService` selects the strategy, checks for an enabled promotion on the requested biller service, and returns the fee, total, and promotion metadata. A promotion is active for the half-open UTC interval `[StartsAt, EndsAt)`. Promotions are persisted in the `feesandcommissions` schema.

## Agent commission rules (FR-17)

An agent-assisted payment earns 40% of the service fee only when its outcome is `Completed` and no promotion waived the fee. Failed and rejected payments are recorded as not eligible; `Unknown` payments stay awaiting outcome and can be reassessed after reconciliation. A unique payment-reference index makes the commission assessment idempotent. The decision reason is stored for audit visibility.

The module persists a pending commission before calling `IAgentCommissionCreditPort`. Credit adapters must be idempotent by payment reference. If a process stops after credit but before marking the record as credited, an idempotent retry completes the record without a duplicate wallet credit. The current API composition uses `WalletAgentCommissionCreditPort` and the simulated payment wallet; the Accounts module can replace that adapter with its durable wallet implementation while preserving the public port.

The Payment Processing application requests the quote before holding funds and supplies the calculated fee to the payment aggregate. On an agent payment, it invokes commission processing after saving the payment outcome. Replaying an idempotent payment request retries pending commission credit.

## HTTP endpoints

- `GET /fees/quote?billerServiceId={id}&category={Electricity|Water|MobileTopUp|Internet}&billAmount={amount}`
- `POST /admin/fees/promotions` (Admin role)
- `GET /admin/fees/promotions/{billerServiceId}` (Admin role)
- `DELETE /admin/fees/promotions/{promotionId}` (Admin role; disables the promotion)

For `/payments`, `Category` may be provided in the request. Agent identity is taken from an authenticated Agent claim, never from a client-supplied `AgentId` field.

## Tests

`tests/PayLink.Tests/FeesAndCommissions` covers all fee strategies, monetary boundaries, promotion periods and disabling, commission eligibility, unknown-to-completed reassessment, and payment-to-fee/commission integration using SQLite and fakes for external wallet credit.
