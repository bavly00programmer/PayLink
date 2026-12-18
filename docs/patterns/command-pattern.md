# Pattern note: Command (unknown payment status retry)

**Module:** Biller Integration (Member 4)

## 1. Problem

When a biller times out (`BillerOutcome.Timeout`), the payment enters `Unknown` and keeps the funds hold (Hard Case #2). PayLink must schedule durable background status queries at 1, 5, and 15 minutes to resolve the payment (`Completed` or `Failed`) without coupling the retry scheduler/worker to specific biller HTTP/status-query implementations.

## 2. Before (naive approach, illustrative, never committed)

```csharp
// Inside BillerRetryProcessor
if (job.BillerCode == "ELECTROCO")
    result = await _electroCoClient.GetStatusAsync(job.PaymentReference);
else if (job.BillerCode == "TOPUPNET")
    result = await _topUpNetClient.GetStatusAsync(job.PaymentReference);
```

Problems: retry scheduling and backoff logic are tangled with biller-specific status query protocols; adding a new biller with status-query support requires editing the retry processor.

## 3. AI prompt used (summary)

"Implement `IBillerRetryCommand` and `QueryBillerStatusCommand` in `BillerIntegration` so `BillerRetryProcessor` executes a single command per due `BillerRetryJob` (1 / 5 / 15 min backoff) and resolves `Unknown` payments via `IPaymentResolutionGateway`. Write failing tests first."

## 4. Critique of the AI output

| AI suggestion | My decision |
|---|---|
| Store `Func<Task<BillerResult>>` delegates in an in-memory timer | **Rejected.** In-memory timers lose jobs on process restart; persisted `BillerRetryJob` rows in `BillerIntegrationDbContext` with `NextAttemptAt`. |
| Throw an exception when a biller has no `IBillerPaymentStatusReader` | **Fixed.** `QueryBillerStatusCommand` returns `BillerOutcome.Timeout` with `STATUS_QUERY_UNSUPPORTED` so the job safely exhausts or awaits callback without crashing the worker. |
| Refund `Unknown` payments after 3 failed retry attempts | **Rejected.** Brief Section 2.5/2.7 forbids auto-refunding `Unknown` payments; exhausting retries marks the job `Exhausted` while keeping the payment `Unknown` and the hold intact. |

## 5. Final design

`IBillerRetryCommand` encapsulates a status-query execution (`ExecuteAsync(billerCode, paymentReference)`). `QueryBillerStatusCommand` indexes all registered `IBillerPaymentStatusReader` instances by `BillerCode` and delegates the query. `BillerRetryProcessor` polls due `BillerRetryJob` rows, invokes the command, and either resolves the payment via `IPaymentResolutionGateway` or schedules the next 1/5/15-minute attempt.

## 6. Where it lives

| Concern | Path |
|---|---|
| Command & scheduler ports | `src/Modules/BillerIntegration/PayLink.Modules.BillerIntegration.Application/Billers/BillerContracts.cs` |
| Retry job entity & backoff | `src/Modules/BillerIntegration/PayLink.Modules.BillerIntegration.Domain/Retries/BillerRetryJob.cs` |
| Command implementation | `src/Modules/BillerIntegration/PayLink.Modules.BillerIntegration.Infrastructure/Retries/QueryBillerStatusCommand.cs` |
| Processor, scheduler & worker | `src/Modules/BillerIntegration/PayLink.Modules.BillerIntegration.Infrastructure/Retries/BillerRetryProcessor.cs`, `BillerRetryScheduler.cs`, `BillerRetryWorker.cs` |
| Tests | `tests/PayLink.Tests/BillerIntegration/BillerRetryProcessorTests.cs`, `tests/PayLink.Tests/Api/BillerRetrySchedulingTests.cs`, `BillerRetryWorkerEndpointTests.cs` |
