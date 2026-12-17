# Pattern note: Adapter (heterogeneous biller protocols)

**Module:** Biller Integration, bridged to Payment Processing (Member 4)

## 1. Problem

PayLink integrates with multiple external billers that speak completely different protocols, payloads, and currencies:
- **ElectroCo** (v2): JSON over HTTP with piasters (`amountPiasters`), `accountNumber`, and HMAC-SHA256 `X-ElectroCo-Signature` headers.
- **AquaCo**: SOAP/XML envelopes with `AccountNumber`, `Amount`, and `SOAPAction` headers.
- **TopUpNet**: Async REST JSON with `202 Accepted` responses and signed webhook callbacks.

Payment Processing and Bill Inquiry must stay decoupled from these protocol quirks so adding or upgrading a biller (NFR-4, Hard Case #8) never forces changes in core payment logic.

## 2. Before (naive approach, illustrative, never committed)

```csharp
if (billerCode == "ELECTROCO")
{
    var piasters = (long)(amount * 100);
    // build JSON + HMAC header, POST /api/v2/payments
}
else if (billerCode == "AQUACO")
{
    // build SOAP XML envelope, POST /soap/pay
}
```

Problems: protocol serialization, signing, and error mapping leak directly into Payment Processing; every new biller or API version upgrade edits the same growing conditional.

## 3. AI prompt used (summary)

"Implement `IBillerAdapter` adapters for ElectroCo v2, AquaCo (SOAP/XML), and TopUpNet (async 202 Accepted) in `BillerIntegration.Infrastructure`, plus an anti-corruption bridge (`BillerGatewayAdapter`) implementing `IBillerGateway` for Payment Processing. Write failing tests first."

## 4. Critique of the AI output

| AI suggestion | My decision |
|---|---|
| Let Payment Processing reference `BillerIntegration.Application` directly | **Rejected.** ADR-004 and ADR-005 require module isolation; `BillerGatewayAdapter` in `PayLink.Api` bridges `IBillerGateway` to `IBillerAdapterFactory`. |
| Treat `HttpRequestException` (unreachable host) as `Timeout` | **Fixed.** Connection refused / DNS failure means the biller was never reached (`Refused` with `BILLER_UNREACHABLE`), whereas `TaskCanceledException` / `OperationCanceledException` means uncertainty (`Timeout`). |
| Modify `PaymentProcessing` for the ElectroCo v2 upgrade (NFR-4) | **Rejected.** Replaced `ElectroCoV1Adapter` with `ElectroCoV2Adapter` solely inside `BillerIntegration.Infrastructure` and swapped its DI registration; `PaymentProcessing` and `BillerCatalog` were untouched. |

## 5. Final design

Every biller implements `IBillerAdapter` (`BillerCode`, `InquireAsync`, `PayAsync`), normalizing external responses into `BillInquiryResult` and `BillerResult` with `BillerOutcome` (`Success`, `Accepted`, `Refused`, `Timeout`). `BillerGatewayAdapter` in `PayLink.Api` translates between Payment Processing's `IBillerGateway` port and `IBillerAdapterFactory` + `IBillerCatalogReader`.

## 6. Where it lives

| Concern | Path |
|---|---|
| Adapter port & contracts | `src/Modules/BillerIntegration/PayLink.Modules.BillerIntegration.Application/Billers/BillerContracts.cs` |
| ElectroCo v2 adapter | `src/Modules/BillerIntegration/PayLink.Modules.BillerIntegration.Infrastructure/Adapters/ElectroCo/ElectroCoV2Adapter.cs` |
| AquaCo SOAP/XML adapter | `src/Modules/BillerIntegration/PayLink.Modules.BillerIntegration.Infrastructure/Adapters/AquaCo/AquaCoAdapter.cs` |
| TopUpNet async adapter | `src/Modules/BillerIntegration/PayLink.Modules.BillerIntegration.Infrastructure/Adapters/TopUpNet/TopUpNetAdapter.cs` |
| Anti-corruption bridge | `src/PayLink.Api/Integrations/BillerGatewayAdapter.cs` |
| Tests | `tests/PayLink.Tests/BillerIntegration/*AdapterTests.cs`, `tests/PayLink.Tests/Api/BillerGatewayAdapterTests.cs`, `tests/PayLink.Tests/Api/HardCase8ExtensibilityTests.cs` |
