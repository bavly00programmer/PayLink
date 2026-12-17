# PayLink: AI Prompt Log (Phase 2, Payment Processing, Member 3)

Same schema as the Phase 1 log (`prompt-log.md`). Prompts are summarised in the Role / Context / Constraints / Output
format shape. Every AI-assisted commit carries the line `AI-assisted: Claude`, and every feature has its failing test
(Red) committed before its implementation (Green).

| Date | Author | Stage | Tool and Model | Prompt | Summary of Answer | Verdict (accepted, fixed, rejected) and why |
|---|---|---|---|---|---|---|
| 2026-12-16 | Member 3 | Domain (State) | Claude | Implement the payment lifecycle (brief 2.5) with the State pattern; tests first. | State classes plus a `Money` value object shared through a common domain library. | **Fixed:** the shared `Money` type breaks ADR-004 (no shared domain abstractions), so plain `decimal` is used. States accepted. |
| 2026-12-16 | Member 3 | Domain (Chain) | Claude | Fraud rules as a Chain of Responsibility with configurable limits; tests first. | Four rule classes, but the daily-total and velocity rules queried the database themselves. | **Fixed:** rules must stay pure. Data is gathered outside and passed in a context object; limits moved to `FraudOptions` bound from configuration. |
| 2026-12-16 | Member 3 | Application | Claude | Handle the biller outcomes: success, refusal, timeout. | Refusal ended in `Refunded`. | **Rejected, then fixed:** the brief says the payment becomes `Failed` and the hold is released. A failing test was written first, then the code changed. Timeout stays `Unknown` and keeps the hold. |
| 2026-12-16 | Member 3 | Application (idempotency) | Claude | Make payment initiation idempotent and safe under concurrent duplicate requests. | First version: look up the key, then insert (check-then-act). | **Rejected:** a concurrency test with 20 simultaneous duplicates proved the race. Replaced by reserve-first: insert under a unique (customer, key) index, the loser re-reads the winner. |
| 2026-12-16 | Member 3 | Infrastructure | Claude | EF Core repository and activity reader (daily total, payments in last minute), tested on SQLite. | Used `SUM` on decimals and `DateTimeOffset` comparisons in SQL. | **Fixed:** SQLite cannot do either reliably. `CreatedAt` is stored as UTC ticks through a value converter and the sum is done in memory. |
| 2026-12-17 | Member 3 | Infrastructure (migration) | Claude | Create the EF migration for the payments tables. | `dotnet ef` failed: the API project has no `Microsoft.EntityFrameworkCore.Design`. | **Fixed:** instead of editing the shared API project file, added a design-time factory inside the PaymentProcessing Infrastructure project. |

## Detailed critique notes

### Entry A: Refusal must end in `Failed` (AI error)
* **Initial prompt:** "Handle the biller outcomes: success, refusal, timeout."
* **What was wrong:** the AI treated refusal as complete refund, so the final state was `Refunded`. Brief hard case 3 says
  the payment becomes `Failed`, the hold is released, and the customer gets an SMS. `Refunded` is a later, separate step.
* **Correction:** the test `Biller_Refusal_Fails_The_Payment_And_Releases_The_Hold` was written first and failed (Red),
  then the service was changed to call `Fail()` and release the hold (Green).

### Entry B: Check-then-insert race (AI error)
* **Initial prompt:** "Make payment initiation idempotent."
* **What was wrong:** looking up the idempotency key and then inserting lets two simultaneous requests both pass the
  lookup, so the customer is charged twice (brief hard case 1, non-functional requirement: zero double charges).
* **Correction:** `ConcurrencyTests` fires 20 concurrent duplicates and asserts a single hold and a single biller call.
  It failed first. The fix inserts first under a unique index and lets the loser return the winner's payment.

### Entry C: Money value object vs ADR-004 (AI error)
* **What was wrong:** a shared `Money` abstraction in a common domain library. ADR-004 forbids shared domain
  abstractions between modules; modules talk only through public Application contracts.
* **Correction:** plain `decimal` with `decimal(18,2)` columns.

### Entry D: Process mistakes found and fixed
* A `.vscode` folder was committed by mistake with `git add .`; it was removed from the commit with
  `git rm -r --cached .vscode` and `git commit --amend` before merging.
* A file paste was truncated and broke the build; the file was restored with `git checkout` and the aggregate was split
  into a `partial class` (`Payment.cs`, `Payment.Restore.cs`) so each file stays small.