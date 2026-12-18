# Hard cases and the automated tests that cover them (Payment Processing, Member 3)

All tests live in `tests/PayLink.Tests`. Run them with `dotnet test`.

| Hard case (brief section 2.7) | Expected behaviour | Automated test(s) |
|---|---|---|
| **#1 Duplicate request** (same idempotency key sent twice or at the same time) | One payment, one hold, one biller call; the second request returns the first payment | `IdempotencyTests.Same_Key_Twice_Returns_The_First_Payment_And_Stores_One`, `PaymentFlowTests.Duplicate_Request_Does_Not_Hold_Funds_Twice`, `PaymentBillerOutcomeTests.Duplicate_Request_Calls_The_Biller_Only_Once`, `ConcurrencyTests.Concurrent_Duplicate_Requests_Charge_Only_Once` (20 simultaneous requests), `PaymentEndpointTests.Duplicate_Request_With_Same_Idempotency_Key_Returns_The_Same_Payment` (HTTP level) |
| **#2 Slow biller** (no answer within 10 seconds) | Payment becomes `Unknown`, the hold is kept, no automatic refund | `PaymentTimeoutTests.Slow_Biller_Makes_Payment_Unknown_And_Keeps_The_Hold`, `PaymentBillerOutcomeTests.Biller_Timeout_Leaves_Payment_Unknown_And_Keeps_The_Hold`, `PaymentStateTests.Unknown_Is_Never_Refunded`, `PaymentEndpointTests.Biller_Timeout_Leaves_The_Payment_Unknown` |
| **#3 Biller refuses** | Payment becomes `Failed` and the hold is released; the customer is told by SMS/Push/Email with the reason and explicit release wording (Notifications module) | `PaymentBillerOutcomeTests.Biller_Refusal_Fails_The_Payment_And_Releases_The_Hold`, `PaymentEndpointTests.Biller_Refusal_Returns_A_Failed_Payment`, `PaymentNotificationEndpointTests.Failed_Payment_Produces_Sent_Notifications_With_Release_Wording`, `NotificationTemplateTests.Failed_Template_Shows_Reason_And_Explicit_Release_Wording`, `NotificationEventServiceTests.Failed_Event_Creates_Rows_With_Failure_Reason_And_Release_Wording` |
| **#4 Two payments, one balance** | Only one payment succeeds; the other is rejected; the balance never goes negative | `ConcurrencyTests.Two_Payments_From_The_Same_Wallet_Only_One_Succeeds`, `PaymentFlowTests.Insufficient_Funds_Rejects_Payment`, `PaymentBillerOutcomeTests.Insufficient_Funds_Never_Calls_The_Biller` |
| **#6 Callback delivered twice** | Applied once | Owned by Member 4 (Biller Integration); not part of this module |

## Other rules covered

| Rule | Tests |
|---|---|
| Lifecycle transitions are enforced (State pattern) | `PaymentStateTests.*`, `PaymentHistoryTests.*` |
| Fraud rules: blocked account, amount 5 to 10,000, daily limit 5,000 basic / 30,000 verified, more than 5 payments in 60 seconds | `FraudRulesTests.*`, `FraudCheckServiceTests.*`, `FraudScreeningAdapterTests.*`, `EfPaymentActivityReaderTests.*` |
| Fraud limits come from configuration | `FraudOptionsConfigurationTests.*` |
| Rejected payments never reach the biller | `PaymentBillerOutcomeTests.Rejected_By_Fraud_Never_Calls_The_Biller`, `PaymentFlowTests.Fraud_Failure_Rejects_Payment_Without_Holding_Funds` |
| Idempotency is enforced by the database (unique index) | `EfPaymentRepositoryTests.*` |
| HTTP contract: Idempotency-Key header is required | `PaymentEndpointTests.Missing_Idempotency_Key_Is_A_Bad_Request` |