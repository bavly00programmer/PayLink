# Pattern note: Chain of Responsibility (fraud checks)

**Module:** Fraud Checks, used by Payment Processing (Member 3)

## 1. Problem

Before money is held, a payment must pass several independent rules (brief section 2.6): account not blocked, single
payment between 5 and 10,000 EGP, daily limit (5,000 basic / 30,000 verified), and velocity (no more than 5 payments in
60 seconds). Rules change often and must be easy to add, reorder or test one by one. The first failing rule must stop
the check and give a clear reason.

## 2. Before (naive approach, illustrative, never committed)

```csharp
if (ctx.IsBlocked) return Fail("blocked");
if (ctx.Amount < 5 || ctx.Amount > 10000) return Fail("amount");
if (ctx.TodayTotal + ctx.Amount > (ctx.IsVerified ? 30000 : 5000)) return Fail("daily limit");
if (ctx.PaymentsInLastMinute >= 5) return Fail("velocity");
return Pass();
```

Problems: one growing method, every rule is tested only through all the others, and the limits are hard-coded.

## 3. AI prompt used (summary)

"Implement the fraud rules as a Chain of Responsibility in the FraudChecks Domain project. Each rule is its own class
with a link to the next rule; the first failure stops the chain. Limits come from an options object, not constants.
Write failing tests first."

## 4. Critique of the AI output

| AI suggestion | My decision |
|---|---|
| Put database queries (today total, last minute) inside the rules | **Rejected.** Rules stay pure; the data is gathered by Payment Processing (`EfPaymentActivityReader`) and passed in a `FraudCheckContext`. |
| Hard-coded limits | **Fixed.** `FraudOptions` is bound from the `FraudChecks` configuration section, with the brief values as defaults. A test checks the binding. |
| Payment Processing calling the FraudChecks classes directly | **Fixed.** An anti-corruption adapter (`FraudScreeningAdapter`) implements the port `IFraudScreening`, so the payment service never depends on the fraud module. |

## 5. Final design

`FraudRule` is an abstract class with `SetNext(next)` (returns `next`, so calls chain fluently) and `Check(context)`:
if the rule fails it returns the failure, otherwise it passes the context to the next rule. `FraudCheckService` builds the
chain once: blocked, amount limits, daily limit, velocity.

## 6. Where it lives

| Concern | Path |
|---|---|
| Context, result, options | `src/Modules/FraudChecks/PayLink.Modules.FraudChecks.Domain/Rules/FraudModels.cs` |
| The four rules | `.../FraudChecks.Domain/Rules/FraudRules.cs` |
| Service that builds the chain | `.../FraudChecks.Application/FraudCheckService.cs`, `IFraudCheckService.cs` |
| Anti-corruption adapter | `src/Modules/PaymentProcessing/.../Infrastructure/Fraud/FraudScreeningAdapter.cs` |
| Activity data (daily total, velocity) | `.../PaymentProcessing.Infrastructure/Persistence/EfPaymentActivityReader.cs` |
| Tests | `tests/PayLink.Tests/FraudChecks/*`, `tests/PayLink.Tests/PaymentProcessing/FraudScreeningAdapterTests.cs`, `EfPaymentActivityReaderTests.cs` |