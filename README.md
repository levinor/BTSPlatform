# BTSPlatform

Bitcoin Trading Simulation Platform built on .NET 8 + React.

## What this project does

1. Creates trading simulations for `BTCUSDT`.
2. Pulls market data from CoinGecko.
3. Produces BUY/SELL/HOLD signals.
4. Executes paper trades in database records.
5. Evaluates quality with signal accuracy, historical backtest, and readiness score.

## Repository structure

- `BTSPlatform.Domain`: domain entities and value objects.
- `BTSPlatform.Application`: use cases, CQRS queries, contracts.
- `BTSPlatform.Infrastructure`: persistence, market providers, integrations.
- `BTSPlatform.API`: minimal API host.
- `bts-frontend`: React UI.
- `infra`: Azure Bicep and deployment notes.
- `docs`: detailed product and operations guides.

## Start here

1. Functional guide: `docs/APP_USAGE_GUIDE.md`
2. Deployment guide (local + Azure): `infra/DEPLOYMENT.md`

The functional guide includes a phase-based readiness calibration table (Dev, Shadow, Pre-Prod, Prod piloto).

## Quick API run (local)

```bash
dotnet restore BTSPlatform.sln
dotnet run --project BTSPlatform.API
```

Swagger:

- `http://localhost:5137/swagger` (dotnet profile)
- `http://localhost:8080/swagger` (docker)

## Key endpoints

- `GET /api/v1/simulations/{id}/signal-performance`
- `GET /api/v1/simulations/{id}/backtest-historical`
- `GET /api/v1/simulations/{id}/portfolio`

## Readiness profiles

- `BacktestReadinessProfiles:ActiveProfile=Conservative|Aggressive`
- Optional fine tuning via `BacktestReadiness__<PropertyName>`

## Notes

- This system is designed for simulation and validation before real money.
- Use `Conservative` profile for production-like validation.