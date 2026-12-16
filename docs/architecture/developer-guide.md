# Developer Guide

## Prerequisites

.NET SDK 10.0.405 (or a compatible 10.0 feature band), Docker Compose, and Git.

## Local SQL Server

Copy `.env.example` to `.env`, set a strong `MSSQL_SA_PASSWORD`, then run:

```sh
docker compose up --build
```

The compose stack starts SQL Server 2022 Developer, waits for its health check, creates the `PayLink` database, then starts the single API. The API is at `http://localhost:8080`; `/health` is liveness-compatible, `/health/live` is liveness, `/health/ready` checks Accounts database connectivity, and `/openapi/v1.json` is available in Development. Stop with `docker compose down`; use `docker compose down -v` only when intentionally deleting local database data.

For IDE launch, configure `ConnectionStrings__PayLink` and `ASPNETCORE_ENVIRONMENT=Development` as environment variables. Do not put real credentials in appsettings.

## Build and verify

```sh
dotnet restore
dotnet format --verify-no-changes
dotnet build -c Release
dotnet test -c Release
```

## EF migrations

Add migrations to the owning module Infrastructure project and context, e.g. `AccountsDbContext` with `PayLink.Modules.Accounts.Infrastructure` as migrations assembly. Do not add cross-module navigations or use another module's DbContext. A migration runner and production migration policy must be decided before deployment.

## Module implementation

Add domain invariants to the module Domain; use cases and public contracts to Application; persistence and external adapters to Infrastructure. Keep REST endpoints in `PayLink.Api`, grouped by module using explicit registration methods. Inter-module calls go through public Application contracts/events only.
