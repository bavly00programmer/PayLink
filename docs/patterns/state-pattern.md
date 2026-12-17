# Pattern note: State (payment lifecycle)

**Module:** Payment Processing (Member 3)

## 1. Problem

A payment moves through a strict lifecycle (brief section 2.5):

`Initiated -> FundsHeld | Rejected`, `FundsHeld -> SentToBiller`, `SentToBiller -> Completed | Failed | Unknown`,
`Unknown -> Completed | Failed`, `Failed -> Refunded`.

Illegal jumps (for example `Completed -> Failed`, or refunding an `Unknown` payment) must be impossible, because they
cause double charges or lost money. Business rule: `Unknown` is never auto-refunded.

## 2. Before (naive approach, illustrative, never committed)

```csharp
public void Fail()
{
    if (Status == PaymentStatus.SentToBiller || Status == PaymentStatus.Unknown)
        Status = PaymentStatus.Failed;
    else
        throw new InvalidOperationException("bad state");
}
// ...the same if/else chain is repeated in every transition method.
```

Problems: transition rules are scattered across 7 methods, easy to forget one, and adding a status means editing all of them.

## 3. AI prompt used (summary)

"Implement the payment lifecycle from the brief with the State pattern in the Domain project. One class per status, each
state only allows its legal transitions, every other transition throws a specific exception. Write the failing tests
first (TDD), then the implementation."

## 4. Critique of the AI output

| AI suggestion | My decision |
|---|---|
| A shared `Money` value object in a common domain library | **Rejected.** ADR-004 forbids shared domain abstractions between modules; plain `decimal` is used. |
| Refusal by the biller ends in `Refunded` | **Fixed.** The brief says the payment becomes `Failed` and the hold is released; `Refund()` is a separate transition. A test pins this. |
| Rebuilding a payment from the database by replaying transitions | **Fixed.** Added `Payment.Restore(...)` which maps a stored status to its state object, so loading never triggers transitions or side effects. |

## 5. Final design

`IPaymentState` has one method per transition. The default implementation throws `InvalidPaymentTransitionException`;
each concrete state overrides only the transitions it allows. `Payment` delegates: `Apply(_state.Fail())`, then records
a history entry (status + timestamp).

## 6. Where it lives

| Concern | Path |
|---|---|
| Status enum | `src/Modules/PaymentProcessing/PayLink.Modules.PaymentProcessing.Domain/Payments/PaymentStatus.cs` |
| State classes | `.../Domain/Payments/States/PaymentStates.cs` |
| Aggregate | `.../Domain/Payments/Payment.cs`, `Payment.Restore.cs` |
| Illegal transition error | `.../Domain/Payments/InvalidPaymentTransitionException.cs` |
| Tests | `tests/PayLink.Tests/PaymentProcessing/PaymentStateTests.cs`, `PaymentHistoryTests.cs` |