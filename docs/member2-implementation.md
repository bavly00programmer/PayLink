# Member 2 Implementation Notes

This change adds the Accounts/Wallet and Biller Catalog application capabilities.

## Added Accounts / Wallet capabilities

- Customer registration with a Basic verification profile and an EGP wallet.
- Agent creation with an agent profile and an EGP wallet.
- Customer verification upgrade to Verified.
- Wallet balance derived from ledger entries.
- Simulated-card and agent-cash top-ups.
- Payment hold, release and capture through the exact `IWalletGateway` port in Payment Processing.
- Customer risk profile adapter through `ICustomerRiskProfileProvider`.
- Wallet hold/release/capture operations are idempotent by payment reference.
- Wallet operations serialize on the wallet row using a serializable transaction and a `LockVersion` update.

## Added Biller Catalog capabilities

- Biller create/update/enable/disable.
- Biller service create/update/enable/disable.
- Required input-field management.
- Public read endpoints return active billers and services only.

## API routes

- `POST /accounts/customers`
- `POST /accounts/login`
- `GET /accounts/me`
- `POST /admin/accounts/agents`
- `PATCH /admin/accounts/customers/{customerId}/verification`
- `GET /wallet`
- `GET /wallet/ledger`
- `POST /wallet/top-ups`
- `POST /agents/wallet-top-ups`
- `GET /billers`
- `GET /billers/{billerId}`
- `POST /admin/billers`
- `PUT /admin/billers/{billerId}`
- `PATCH /admin/billers/{billerId}/status`
- `POST /admin/billers/{billerId}/services`
- `PUT /admin/biller-services/{serviceId}`
- `PATCH /admin/biller-services/{serviceId}/status`
- `POST /admin/biller-services/{serviceId}/required-fields`
- `PUT /admin/required-input-fields/{fieldId}`

Admin routes require the `Admin` role; agent cash top-up requires the `Agent` role. The login endpoint issues an Identity bearer token.

## Create the EF Core migrations

Run these from the repository root in PowerShell after starting SQL Server and setting the same connection string used by the application:

```powershell
$env:ConnectionStrings__PayLink = "Server=localhost,1433;Database=PayLink;User Id=sa;Password=YOUR_SA_PASSWORD;Encrypt=True;TrustServerCertificate=True"

dotnet ef migrations add InitialAccounts `
  --project src/Modules/Accounts/PayLink.Modules.Accounts.Infrastructure `
  --startup-project src/PayLink.Api `
  --context AccountsDbContext `
  --output-dir Persistence/Migrations

dotnet ef migrations add InitialBillerCatalog `
  --project src/Modules/BillerCatalog/PayLink.Modules.BillerCatalog.Infrastructure `
  --startup-project src/PayLink.Api `
  --context BillerCatalogDbContext `
  --output-dir Persistence/Migrations
```

Apply all three module migrations:

```powershell
dotnet ef database update `
  --project src/Modules/Accounts/PayLink.Modules.Accounts.Infrastructure `
  --startup-project src/PayLink.Api `
  --context AccountsDbContext

dotnet ef database update `
  --project src/Modules/BillerCatalog/PayLink.Modules.BillerCatalog.Infrastructure `
  --startup-project src/PayLink.Api `
  --context BillerCatalogDbContext

dotnet ef database update `
  --project src/Modules/PaymentProcessing/PayLink.Modules.PaymentProcessing.Infrastructure `
  --startup-project src/PayLink.Api `
  --context PaymentProcessingDbContext
```

The Accounts, Biller Catalog, and Payment Processing context factories honor `ConnectionStrings__PayLink`. If the environment variable is not set, they use a LocalDB design-time fallback.

## Validation

Run:

```powershell
dotnet restore
dotnet build PayLink.slnx
dotnet test tests/PayLink.Tests/PayLink.Tests.csproj
```

The test project now includes SQLite-based wallet gateway tests and Biller Catalog domain tests. The SQL Server-specific concurrency behavior should additionally be exercised against SQL Server with two independent DbContext instances before treating Hard Case #4 as fully verified.

## Integration notes / remaining coordination

- `IWalletGateway` and `ICustomerRiskProfileProvider` are registered by Accounts before Payment Processing registers its temporary adapters with `TryAdd`; therefore the Accounts implementations win in the production DI container.
- The Payment Processing module still owns payment status history and its own payment tables.
- The Biller Catalog API is implemented, but Payment Processing's current `InitiateAsync` does not yet validate that the supplied `BillerServiceId` exists and is active. This needs a small API/application contract agreement with Member 3 before final integration.
- The current payment port does not expose a completed-payment refund credit operation. Failed-payment hold release is implemented; FR-27's completed-payment refund needs the team/instructor's agreed refund contract because the project brief has a lifecycle ambiguity.
- The `Admin` role must be assigned to an initial administrator account before protected admin routes can be used. For local development only, `docs/devops/seed-local-admin.sql` promotes a previously registered account.
