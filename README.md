# BTSPlatform (Bitcoin Trading Simulation Platform)

Clean Architecture baseline in .NET 8, designed to evolve into a production-ready Bitcoin trading platform.

## Solution Structure

- `BTSPlatform.Domain`: Core business model and domain rules.
- `BTSPlatform.Application`: Use cases, contracts, and architecture abstractions.
- `BTSPlatform.Infrastructure`: External concerns and implementations.
- `BTSPlatform.API`: Minimal API host and composition root.

## Clean Architecture Dependency Rules

- Domain depends on nothing.
- Application depends only on Domain.
- Infrastructure depends on Application and Domain.
- API depends on Application and Infrastructure.

## Current Capabilities

- Start simulation (in-memory).
- Query simulation list and details.
- Provider abstraction placeholders for Binance/Coinbase.
- Trading engine and ML integration extension points.
- Docker files for local container execution.

## Run Locally

```bash
dotnet restore BTSPlatform.sln
dotnet run --project BTSPlatform.API
```

Swagger UI:

- `http://localhost:5112/swagger` (launch profile)
- `http://localhost:8080/swagger` (Docker)

## Run with Docker

```bash
docker compose up --build
```

## Next Extension Paths

- Replace in-memory persistence with EF Core + PostgreSQL.
- Add background worker for live simulation loops.
- Implement real exchange clients for Binance/Coinbase.
- Integrate ML signal inference via dedicated service.