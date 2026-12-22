# BTSPlatform

[![CI](https://github.com/levinor/BTSPlatform/actions/workflows/deploy.yml/badge.svg?branch=main)](https://github.com/levinor/BTSPlatform/actions/workflows/deploy.yml)
![.NET 8](https://img.shields.io/badge/.NET-8-512BD4)
![PostgreSQL 16](https://img.shields.io/badge/PostgreSQL-16-4169E1)
![React + TypeScript](https://img.shields.io/badge/React-TypeScript-61DAFB)

A Bitcoin paper-trading and backtesting platform. It started life as *"an AI that predicts BTC and trades
automatically"*. It ended up as something more useful: a system that can tell you, honestly and
reproducibly, whether a trading strategy is worth real money.

**Status: parked on purpose.** The measurements say this strategy does not beat buying and holding, so I
stopped before spending more time on it. How I got there is the interesting part, and it is written down below.

---

## The short version

| | |
|---|---|
| **Problem** | Can an automated strategy trade BTC profitably after fees? |
| **What I found** | The original "machine learning" was hand-written rules that never learned anything. The sell path never worked, there were no fees, and there was no benchmark, so the results it showed meant nothing. |
| **What I built** | One trading engine shared by live paper trading and backtesting, with fees, slippage, stops, cash accounting and a buy & hold benchmark, plus a test that proves live and backtest give identical results. |
| **Result** | Over one year of real Binance data the strategy lost **−41.5%**, against **−31.2%** for buy & hold. Fees alone cost **10.5%** of capital over 364 trades. |
| **Decision** | I parked it, with a written kill criterion and a plan for resuming ([docs/ROADMAP.md](docs/ROADMAP.md), section 0). |

Backtest: BTC/USDT, 4h candles, 2025-12-01 → 2026-12-01, 1,000 USDT, 0.1% taker fee + 0.05% slippage.
It is reproducible with the `backtest-historical` endpoint below.

---

## Why this is in my portfolio

This is not a project that makes money. It shows how I work on a system whose premise is wrong:

1. **Review before building.** A code review showed that the "ML provider" was fixed weights over
   EMA/RSI, the same signals the main engine already used, so they were counted twice. Selling
   failed on its second iteration, so stop-losses never fired. Backtests ignored fees and compared
   against zero, not against holding.
2. **Measure before optimising.** I fixed the accounting, added fees, slippage and a buy & hold baseline,
   and made the backtest run the same code as live trading, so its numbers say something about live behaviour.
3. **Decide with evidence.** The honest numbers were bad. I did not keep tuning parameters until
   a backtest looked good, which is the classic way to fool yourself. I wrote down a criterion for what would
   justify continuing, and stopped.

### On AI and LLMs

- **The fake ML was removed, not dressed up.** Predicting short-term BTC direction is close to a coin flip,
  and any edge is usually smaller than the fees. If machine learning ever comes back, it belongs in position sizing
  (volatility is much more predictable than direction), behind the same `IStrategy` port and the same
  walk-forward validation.
- **LLMs are not in the decision loop.** They are not time-series models, they are not deterministic, and they
  cannot be backtested honestly because they have seen historical prices during training.
- **AI-assisted engineering.** The rebuild was done with Claude Code as a pair programmer, with a deliberate process:
  1. design proposal and human approval;
  2. implementation with tests;
  3. review by an independent AI agent;
  4. fixes;
  5. pull request reviewed by GitHub Copilot.

  Each review round found real defects, for example a cached in-progress candle being treated as closed,
  or an HTTP timeout skipping the stop-loss. All fixes are in the PR history.

---

## Architecture

Clean / hexagonal architecture: the domain has no dependencies, the application layer defines ports, and
infrastructure implements them.

```mermaid
flowchart LR
    subgraph API["BTSPlatform.API (minimal API)"]
        EP[Endpoints + error mapping]
    end
    subgraph APP["BTSPlatform.Application"]
        ENG[TradingCycleEngine]
        LIVE[LiveTradingCycle]
        BT[Backtest query handler]
        PORTS{{"Ports: IClock · ICandleFeed · IBroker · repositories"}}
    end
    subgraph DOM["BTSPlatform.Domain"]
        AGG[TradingSimulation aggregate<br/>cash · positions · fees]
        STRAT[IStrategy<br/>IndicatorScoreStrategy]
        RISK[RiskPolicy<br/>sizing · stop-loss · take-profit]
    end
    subgraph INF["BTSPlatform.Infrastructure"]
        FEED[BinanceCandleFeed]
        DB[(PostgreSQL · EF Core)]
        RUN[SimulationRunnerService]
    end

    EP --> LIVE & BT
    RUN --> LIVE
    LIVE --> ENG
    BT --> ENG
    ENG --> STRAT & RISK & AGG
    ENG --> PORTS
    FEED -. implements .-> PORTS
    DB -. implements .-> PORTS
```

| Project | Responsibility |
|---|---|
| `BTSPlatform.Domain` | `TradingSimulation` aggregate (cash, positions, fees, optimistic concurrency), pure strategies, risk policy, technical indicators, value objects (`Candle`, `Timeframe`, `Price`, `FeeSchedule`). |
| `BTSPlatform.Application` | `TradingCycleEngine` (the single trading algorithm), the live cycle, the backtest, CQRS queries, and the ports. |
| `BTSPlatform.Infrastructure` | Binance public market data (paginated klines, closed candles only), EF Core + PostgreSQL, the background runner. |
| `BTSPlatform.API` | Minimal API, Swagger, mapping of request errors to HTTP status codes. |
| `bts-frontend` | React + Vite + TypeScript dashboard (simulations, market, trades, portfolio, backtest). |

### Key design decisions

1. **One engine for live trading and backtesting.**
   - *Decision:* `TradingCycleEngine` runs both. Live mode calls it on every runner tick; the backtest
     calls it once per historical candle.
   - *Why:* a backtest that runs different code from production measures nothing.
   - *Proof:* `LiveBacktestEquivalenceTests` replays the same history through both paths and asserts
     identical trades, fees and equity, candle by candle.
2. **Decide only on closed candles, once per candle.**
   - The strategy is a pure function of closed candles, so live decisions can be reproduced exactly.
   - A candle counts as closed only if it was already closed when it was *fetched*, so a cached page
     can never leak partial prices.
   - Live trading skips candles that closed too long ago, instead of trading an old signal at today's price.
3. **Stops are checked more often than the strategy decides.**
   - Live: stop-loss and take-profit are checked on every tick (60 s).
   - Backtest: they are checked against each candle's low and high. A gap through the level fills at the
     open, not at the level, so backtests are not flattered by fills that could never happen.
   - If the candle feed fails, the stops still run on the latest price.
4. **The aggregate owns the money.**
   - `TradingSimulation` enforces cash, position sizing, fees, slippage and the minimum order size, and
     values open positions at liquidation value (exit fees included).
   - Concurrent updates are rejected with an optimistic concurrency check (HTTP 409) instead of silently losing a trade.
5. **Always compare against buy & hold.**
   - Every backtest reports the strategy against buying at the first evaluated candle and holding, net of the same costs.
   - The question is never "did it make money?" but "did it beat doing nothing clever?"
6. **Errors map to HTTP status codes only where the request is at fault.**
   - Only `InvalidRequestException` becomes a 400, and conflicts become a 409.
   - An `ArgumentException` from a bug stays a 500, so defects are not reported as client mistakes.
   - Backtest requests are bounded (candle budget, date range, lookahead) before any data is downloaded.

---

## Quality

- **120 automated tests** (xUnit) across domain, application and infrastructure. They include:
  - accounting identities and fee rounding;
  - gap and stop fills;
  - cache edge cases around candle close;
  - concurrency conflicts;
  - the live-versus-backtest equivalence test.
- **Tests run against real PostgreSQL 16 in CI**, with a fresh database per test built from the real migrations.
  Locally they fall back to in-memory SQLite.
- **CI on every pull request:** build with warnings as errors, tests on PostgreSQL and SQLite, and the frontend build.
- **Migrations are reviewed by hand**, for example a destructive schema change written as drop/add rather than the rename EF guessed.

---

## Running it

**Requirements:** Docker. To run the API outside Docker you also need the .NET 8 SDK. Node.js is only needed for the
frontend: **20.19+ or 22.12+** (required by Vite 8).

> **Upgrading an existing database? Back it up first.** Migrations run automatically on startup in Development,
> and the Phase 1.A migration deletes all existing simulations and their history (a deliberate reset when the
> engine changed). A fresh database is not affected.

### Everything in Docker (API + PostgreSQL)

```bash
docker compose up --build
```

- Swagger: <http://localhost:8080/swagger>. Both ports are bound to `127.0.0.1` only, because the API has no authentication.
- Migrations are applied on startup. Market data comes from Binance's public API, so no API key is needed.

```bash
# Start a paper-trading simulation (the background runner ticks every 60 s)
curl -X POST http://localhost:8080/api/v1/simulations \
     -H "Content-Type: application/json" \
     -d '{"symbol":"BTCUSDT","initialCapital":1000}'

# Backtest one year through the same engine, compared with buy & hold
curl "http://localhost:8080/api/v1/simulations/<id>/backtest-historical?fromUtc=2025-12-01T00:00:00Z&toUtc=2026-12-01T00:00:00Z"
```

### Frontend

```bash
cd bts-frontend
npm install
npm run dev          # http://localhost:3000, proxies /api to http://localhost:5137
```

The dev proxy expects the API on port 5137, which is the port of `dotnet run --project BTSPlatform.API`.
If you run the API in Docker instead (port 8080), change the proxy target in `vite.config.ts`.

### Tests

```bash
dotnet test BTSPlatform.sln                                   # SQLite in memory
BTS_TEST_POSTGRES="Host=localhost;Username=bts;Password=bts" \
  dotnet test BTSPlatform.sln                                 # against the Compose PostgreSQL
```

Leave `Database` out of `BTS_TEST_POSTGRES`: each test creates and drops its own database, so the role needs
permission to create databases (the Compose `bts` user has it).

### Main endpoints

| Method | Route | Purpose |
|---|---|---|
| `POST` | `/api/v1/simulations` | Start a paper-trading simulation |
| `GET` | `/api/v1/simulations/{id}/portfolio` | Cash, positions, PnL, ROI, fees |
| `GET` | `/api/v1/simulations/{id}/backtest-historical` | Replay history through the live engine, versus buy & hold |
| `GET` | `/api/v1/simulations/{id}/trades` · `/signals` · `/positions` | Trade, signal and position history |

The full list is in Swagger.

---

## Limitations and what I would do next

- **Simulation only:** no real orders are sent to an exchange.
- **No authentication:** the API is meant for local use. It must not be exposed publicly without App Service
  authentication or network restrictions (see `infra/DEPLOYMENT.md`).
- **One asset, one strategy:** BTC/USDT only, with an RSI + EMA + MACD score on 4h candles. That is a textbook
  strategy, and the results above are what such strategies usually deliver after costs.
- **No historical store yet:** the backtest downloads candles on every request.
- **Docs language:** the functional guide and roadmap in `docs/` are in Spanish; the code, README and deployment guide are in English.

If I picked it up again, the plan is in [docs/ROADMAP.md](docs/ROADMAP.md) (in Spanish):

1. A shared candle store from 2019.
2. Risk-adjusted metrics: CAGR, Sharpe, Sortino, drawdown and recovery time.
3. Walk-forward validation with in-sample/out-of-sample comparison.
4. Simple baselines: DCA and a 60/40 rebalance.
5. A daily trend-following strategy with volatility sizing.
6. A **pre-registered kill criterion**: if the best strategy does not clearly beat DCA out of sample on a
   risk-adjusted basis, with less than half the drawdown, stop and simply buy BTC every week.

---

## License

[MIT](LICENSE)

*Not financial advice. This is an engineering project, and its main result is that the strategy should not be used.*
