# Pattern note: Factory (biller adapter resolution)

**Module:** Biller Integration (Member 4)

## 1. Problem

At runtime, Bill Inquiry, Payment Processing, and retry workers only know a biller's `BillerCode` (from `BillerCatalog`). They need the matching `IBillerAdapter` without knowing concrete adapter classes, HTTP client configurations, or how many billers are registered (Hard Case #8: onboarding a new biller via configuration/DI without modifying existing module code).

## 2. Before (naive approach, illustrative, never committed)

```csharp
public IBillerAdapter Resolve(string billerCode) => billerCode.ToUpperInvariant() switch
{
    "ELECTROCO" => _electroCoAdapter,
    "AQUACO" => _aquaCoAdapter,
    "TOPUPNET" => _topUpNetAdapter,
    _ => throw new InvalidOperationException("Unknown biller")
};
```

Problems: every new biller requires editing the switch statement and injecting another concrete type into the factory constructor, violating Open/Closed and Hard Case #8.

## 3. AI prompt used (summary)

"Implement `BillerAdapterFactory` implementing `IBillerAdapterFactory` using `IEnumerable<IBillerAdapter>` injected by DI, resolving adapters case-insensitively by `BillerCode` and throwing `BillerAdapterNotFoundException` when missing. Write tests first."

## 4. Critique of the AI output

| AI suggestion | My decision |
|---|---|
| Resolve adapters using `IServiceProvider.GetKeyedService` with string keys | **Rejected.** Keyed services couple callers to DI container extensions; injecting `IEnumerable<IBillerAdapter>` keeps `BillerAdapterFactory` plain C# and trivial to unit test. |
| Return `null` when a biller code is not registered | **Fixed.** Returning `null` pushes null-checks onto every caller; throwing `BillerAdapterNotFoundException` fails fast with the missing `BillerCode`. |
| Case-sensitive dictionary lookup | **Fixed.** Uses `StringComparer.OrdinalIgnoreCase` so `"electroco"` and `"ELECTROCO"` resolve identically. |

## 5. Final design

`BillerAdapterFactory` receives `IEnumerable<IBillerAdapter>`, validates that each adapter declares a non-empty `BillerCode`, and indexes them in a case-insensitive dictionary. Onboarding a new biller (such as `GasCoAdapter` in Hard Case #8) only requires registering `IBillerAdapter` in DI and adding the catalog entry.

## 6. Where it lives

| Concern | Path |
|---|---|
| Factory interface & exception | `src/Modules/BillerIntegration/PayLink.Modules.BillerIntegration.Application/Billers/BillerContracts.cs` |
| Factory implementation | `src/Modules/BillerIntegration/PayLink.Modules.BillerIntegration.Infrastructure/Adapters/BillerAdapterFactory.cs` |
| DI registration | `src/Modules/BillerIntegration/PayLink.Modules.BillerIntegration.Infrastructure/DependencyInjection.cs` |
| Tests | `tests/PayLink.Tests/BillerIntegration/BillerAdapterFactoryTests.cs`, `tests/PayLink.Tests/Api/HardCase8ExtensibilityTests.cs` |
