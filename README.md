# PayLink

Bill-payment and wallet backend (ASP.NET Core / .NET 10, PostgreSQL 16).

## Requirements

- Docker Desktop (with Docker Compose)

## Run the system

```bash
git clone https://github.com/bavly00programmer/PayLink.git
cd PayLink
docker compose up --build
```

Then open <http://localhost:8080/health>. Expected response: `"healthy"`.

To stop and clean up:

```bash
docker compose down -v
```

## Run tests locally

Requires the .NET 10 SDK.

```bash
dotnet test -c Release
```

## Project structure

| Path | Content |
|---|---|
| `src/PayLink.Api` | ASP.NET Core Web API |
| `tests/PayLink.Tests` | xUnit tests |
| `docs/` | Requirements, design diagrams, prompt log |
| `.github/workflows/ci.yml` | CI: restore, format check, build, test, Docker image |
