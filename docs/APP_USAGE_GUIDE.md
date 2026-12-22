# BTSPlatform - Guia completa de uso

## 1. Que es esta app

BTSPlatform es una plataforma de simulacion de trading para Bitcoin con tres objetivos:

1. Generar decisiones BUY/SELL/HOLD para `BTCUSDT`.
2. Simular ejecucion de operaciones sin usar dinero real.
3. Medir calidad del sistema (accuracy, retorno, drawdown, readiness para produccion).

No ejecuta operaciones reales en Binance en el flujo normal actual.

## 2. Arquitectura funcional (resumen)

- Frontend React: visualiza simulaciones, mercado, historial y portfolio.
- API .NET 8: orquesta simulaciones, consultas y metrica de rendimiento.
- PostgreSQL: guarda simulaciones, trades, posiciones, senales y market data.
- Binance (API publica, sin clave): fuente de precios y velas historicas.

## 3. Flujo recomendado de uso (paso a paso)

1. Inicia API + BD (ver deploy guide).
2. Abre frontend.
3. Crea una simulacion en Dashboard.
4. Revisa `Market` para ver precio, velas y senales recientes.
5. Revisa `Trades` para ver ejecuciones simuladas.
6. Revisa `Portfolio` para:
   - PnL y win rate
   - Signal Accuracy
   - Backtest historico
   - Readiness score

## 4. Navegacion de la app

Rutas frontend:

- `/` -> Dashboard
- `/simulation/{id}/market` -> Vista de mercado y senales
- `/simulation/{id}/trades` -> Historial de operaciones
- `/simulation/{id}/portfolio` -> KPI, accuracy, backtest y readiness

## 5. Significado de los parametros de la UI

### 5.1 Dashboard -> New Simulation

- `Symbol`: par de trading (ejemplo: `BTCUSDT`).
- `Initial Capital`: capital inicial simulado en USD.
- `Exchange` (optional): nombre de proveedor preferido.

### 5.2 Portfolio -> controles de Signal Performance

- `Lookahead min`: cuantos minutos hacia delante se evalua si la senal fue correcta.
- `Hold tol %`: tolerancia de movimiento para considerar una senal HOLD como correcta.

Regla de evaluacion:

- BUY correcto si el precio sube al menos `Hold tol %` en la ventana.
- SELL correcto si el precio baja al menos `Hold tol %` en la ventana.
- HOLD correcto si el cambio absoluto es menor a `Hold tol %`.

### 5.3 Portfolio -> controles de Backtest

- `BT days`: dias historicos usados para el walk-forward backtest.
- `BT lookahead`: ventana futura para evaluar acierto de cada senal en backtest.
- `BT size`: tamano de orden por compra simulada.
- `BT max`: exposicion maxima simultanea de posicion.
- `Stop %`: stop-loss relativo al precio medio de entrada.
- `Take %`: take-profit relativo al precio medio de entrada.

## 6. Endpoints clave y parametros

### 6.1 Simulaciones

- `POST /api/v1/simulations`
- `GET /api/v1/simulations`
- `GET /api/v1/simulations/{id}`

### 6.2 Datos de trading

- `GET /api/v1/simulations/{id}/signals?limit=200`
- `GET /api/v1/simulations/{id}/portfolio?currentMarketPrice=...`
- `GET /api/v1/simulations/{id}/trades?limit=...`
- `GET /api/v1/simulations/{id}/market?limit=...`

### 6.3 Accuracy rapido de senales

- `GET /api/v1/simulations/{id}/signal-performance`

Query params:

- `limit` (default 200)
- `lookaheadMinutes` (default 60)
- `holdTolerancePercent` (default 0.005 = 0.5%)

### 6.4 Backtest historico robusto

- `GET /api/v1/simulations/{id}/backtest-historical`

Query params principales:

- `fromUtc`, `toUtc` (ISO 8601)
- `lookaheadMinutes`
- `holdTolerancePercent`
- `orderSizeFraction` (fraccion del capital por compra, p. ej. `0.25` = 25 %)
- `maxExposureFraction` (fraccion maxima del capital invertida en BTC, p. ej. `1.0` = 100 %)
- `stopLossPercent`, `takeProfitPercent` (fracciones: `0.05` = 5 %)
- `maxCurvePoints`

Los parametros que no se envian toman el valor de la configuracion activa (secciones `TradingDecision` y `Risk`),
asi que por defecto el backtest usa exactamente la misma configuracion que la simulacion en vivo.
El resultado incluye comisiones y slippage (`totalFeesPaid`) y se compara con comprar y mantener
(`buyAndHoldReturn`, `excessReturn` = retorno de la estrategia − retorno de comprar y mantener).

## 7. Como interpretar los resultados

### 7.1 Accuracy

- `accuracy` = `correctSignals / evaluatedSignals`
- `buyAccuracy`, `sellAccuracy`, `holdAccuracy` desglosan por tipo de senal.

Regla practica:

1. < 0.50: debil.
2. 0.50-0.55: marginal.
3. 0.55-0.60: aceptable para shadow.
4. > 0.60: fuerte (si el resto acompana).

### 7.2 PnL y retorno

- `totalReturn` positivo no garantiza robustez.
- Evaluar junto a `maxDrawdown` y cantidad de trades.

### 7.3 Drawdown

- `maxDrawdown` mide la peor caida desde pico de equity.
- Cuanto menor, mejor control de riesgo.

### 7.4 Readiness

`readiness` resume el estado de produccion:

- `NotReady`: no usar dinero real.
- `ShadowOnly`: solo paper/shadow.
- `ReadyCandidate`: candidato a piloto con riesgo limitado.

Campos:

- `score` (0-100)
- `strengths`
- `risks`
- `recommendation`

## 8. Valores esperados al testear en local

Con modelo actual y parametros por defecto, es normal ver:

1. Accuracy entre 0.40 y 0.60 segun ventana y periodo.
2. Pocos trades ejecutados en periodos cortos.
3. Score de readiness en `NotReady` o `ShadowOnly` al inicio.

Si siempre ves `evaluatedSignals = 0`, suele ser por:

1. Ventana `lookahead` muy grande para el rango disponible.
2. Rango temporal demasiado corto.
3. Pocos datos historicos de Binance para ese corte (el par empieza en agosto de 2017).

## 9. Configuracion de readiness por perfiles

La app soporta perfiles via config:

- `BacktestReadinessProfiles:ActiveProfile`
- `BacktestReadinessProfiles:Conservative`
- `BacktestReadinessProfiles:Aggressive`

Produccion suele usar `Conservative`.
Desarrollo puede usar `Aggressive` para experimentar.

### 9.1 Significado de llaves `BacktestReadiness`

- `MinSignalsStrong`, `MinSignalsModerate`: cuantos casos evaluados necesitas para tener confianza estadistica.
- `AccuracyStrong`, `AccuracyGood`, `AccuracyBaseline`, `AccuracyWeak`: bandas de calidad para clasificar precision.
- `ReturnStrong`, `ReturnGood`, `ReturnNonNegative`, `ReturnWeakNegative`: umbrales de retorno historico.
- `DrawdownExcellent`, `DrawdownAcceptable`, `DrawdownElevated`: limites de riesgo por caida maxima.
- `MinTradesStrong`, `MinTradesModerate`: minimo de operaciones para evitar conclusiones con muestra pequena.
- `ScoreReadyCandidate`, `ScoreShadowOnly`: cortes finales para nivel readiness.

Regla practica de tuning:

1. Si quieres ser mas estricto: sube accuracy minima, sube minTrades y baja drawdown tolerado.
2. Si quieres ser mas permisivo: baja accuracy minima, baja minTrades y permite mas drawdown.
3. Cambia una cosa cada vez y re-evalua resultados para evitar sesgo.

## 10. Como cambiar parametros

### 10.1 Sin recompilar (recomendado)

- Cambia valores en `appsettings.*.json`.
- O usa variables de entorno en formato:
  - `BacktestReadinessProfiles__ActiveProfile`
  - `BacktestReadiness__ScoreReadyCandidate`

### 10.2 Ejemplos rapidos

Windows PowerShell:

```powershell
$env:BacktestReadinessProfiles__ActiveProfile='Aggressive'
dotnet run --project BTSPlatform.API
```

Docker:

```bash
docker run -e BacktestReadinessProfiles__ActiveProfile=Conservative ...
```

## 11. Criterio operativo recomendado antes de real money

Checklist sugerido:

1. Accuracy >= 0.55 en periodo suficientemente largo.
2. maxDrawdown dentro de tu limite de riesgo.
3. Retorno positivo y estable en multiples ventanas.
4. Conteo de trades suficiente para evitar sesgo de muestra pequena.
5. Readiness al menos `ShadowOnly` sostenido; ideal `ReadyCandidate`.

## 12. Limitaciones actuales importantes

1. No hay componente de ML: la estrategia es una puntuacion de indicadores (EMA, MACD, RSI). El ML real, si llega, es de la fase 3.
2. La simulacion y el backtest usan el mismo motor: la estrategia decide una vez por vela cerrada de 4h (configurable en `TradingDecision:Timeframe`); el stop-loss y el take-profit se vigilan en cada vuelta del bucle (cada 60 s) en vivo, y con el minimo y el maximo de cada vela en el backtest. Una simulacion nueva o reanudada no opera sobre una vela que cerro hace mas de 15 minutos (`TradingDecision:MaxDecisionDelayMinutes`): espera al siguiente cierre de vela, que con 4h puede tardar hasta 4 horas. Asi opera al mismo precio que usaria el backtest.
3. Se modelan comisiones (las del exchange) y slippage (0,05 %), pero no la latencia ni la profundidad del libro.
4. Las velas vienen de la API publica de Binance; hasta el bloque 1.B no se guardan en una tabla comun, asi que el backtest las descarga en cada ejecucion.

Por eso, aunque el score sea alto, se recomienda fase shadow antes de dinero real.

## 13. Tabla de calibracion recomendada por fase

Esta tabla sirve como punto de partida. Ajustala segun tu tolerancia al riesgo y resultados historicos.

| Fase | Objetivo | Perfil sugerido | Accuracy minima | Max drawdown objetivo | Min trades | Min signals | Nivel readiness minimo para avanzar |
|------|----------|-----------------|-----------------|-----------------------|------------|-------------|-------------------------------------|
| Dev | Validar que todo funciona extremo a extremo | Aggressive | 0.50 | <= 0.22 | >= 5 | >= 40 | ShadowOnly |
| Shadow | Validar estabilidad sin dinero real | Aggressive afinado o Conservative relajado | 0.53 | <= 0.15 | >= 8 | >= 60 | ShadowOnly sostenido |
| Pre-Prod | Preparar piloto con riesgo limitado | Conservative | 0.55 | <= 0.10 | >= 12 | >= 90 | ReadyCandidate puntual |
| Prod piloto | Operar con capital pequeno y controlado | Conservative estricto | 0.58 | <= 0.08 | >= 20 | >= 120 | ReadyCandidate sostenido |

### 13.1 Como traducir la tabla a configuracion

Llaves principales a ajustar en `BacktestReadiness`:

- Accuracy: `AccuracyStrong`, `AccuracyGood`, `AccuracyBaseline`, `AccuracyWeak`
- Drawdown: `DrawdownExcellent`, `DrawdownAcceptable`, `DrawdownElevated`
- Muestra: `MinTradesStrong`, `MinTradesModerate`, `MinSignalsStrong`, `MinSignalsModerate`
- Corte de score: `ScoreReadyCandidate`, `ScoreShadowOnly`

Ejemplo para endurecer produccion:

1. Sube `AccuracyGood` y `AccuracyStrong`.
2. Baja `DrawdownAcceptable`.
3. Sube `MinTradesStrong` y `MinSignalsStrong`.
4. Sube `ScoreReadyCandidate`.

### 13.2 Criterio de avance entre fases

Recomendacion practica:

1. Exige el nivel minimo durante varias ejecuciones, no solo una.
2. Si hay alta variabilidad entre ventanas de tiempo, no avances de fase.
3. Si accuracy sube pero drawdown empeora, prioriza control de riesgo antes de avanzar.
