# BTSPlatform - Revision tecnica y hoja de ruta

> Revision realizada el 2026-12-19. Las fases se marcan como completadas a medida que se cierran.

## 1. Conclusiones de la revision

### 1.1 Estado actual

- El componente "ML" (`MarketMomentumMachineLearningSignalProvider`) **no aprende**: son reglas fijas con pesos elegidos a mano. Ademas repite EMA/RSI, que ya usa el motor principal, asi que la misma informacion cuenta dos veces.
- La arquitectura por capas (Domain / Application / Infrastructure / API) es una buena base.

### 1.2 Viabilidad de predecir el precio de BTC

- **Direccion a corto plazo:** casi impredecible. Las mejores tasas de acierto publicadas rondan el 50-55 %, y la ventaja suele ser menor que las comisiones.
- **Volatilidad:** si es razonablemente predecible. Es el uso mas sensato del ML: decidir **cuanto** arriesgar, no **si** comprar.
- **Rentabilidad:** con un 0,1 % de comision por operacion (0,2 % ida y vuelta) y muchas operaciones, es muy probable acabar por debajo de comprar y mantener. Esa es la referencia que hay que batir, no el cero.

### 1.3 LLMs (ChatGPT y similares)

- No sirven para predecir precios: no son modelos de series temporales, no son deterministas y no admiten un backtest honesto, porque ya han visto los precios historicos durante su entrenamiento.
- Uso valido: explicar decisiones en lenguaje natural o aportar el sentimiento de las noticias como un dato mas. **Nunca** como disparador de ordenes.

## 2. Hallazgos en el codigo

### Criticos

- [ ] **La simulacion no puede vender.** `SimulationTradeExecutionGateway.ExecuteSellAsync` hace un `while (true)` con `GetOldestOpenBySimulationAsync` sin guardar los cambios. En la segunda vuelta recibe la misma posicion, ya cerrada en memoria, y `Close()` lanza una excepcion. El ciclo falla y nunca se ejecutan las ventas, el stop-loss ni el take-profit.
- [ ] **Sin comisiones ni slippage** en la simulacion ni en el backtest (`BinanceExchangeProvider` define 0.001, pero nadie lo usa).
- [ ] **Se ignora `InitialCapital`** en la simulacion en vivo: compra 0,1 BTC por orden sin comprobar el efectivo disponible.
- [ ] **El backtest no prueba la estrategia que corre en vivo**: no incluye el componente "ML" y tiene sus propios indicadores copiados y pegados.
- [ ] **El timeframe de las velas depende del rango pedido** (`BinanceMarketDataProvider.ResolveInterval`): 30 dias dan velas de 1 h, 7 dias de 15 min y menos de 6 h de 1 min.

### Importantes

- [ ] Ciclo cada 5 s con velas de 1 h: compra repetida cada 5 s hasta llenar `MaxPositionSize`.
- [ ] Usa la vela que aun no ha cerrado y anade el precio actual como si fuera una vela mas.
- [ ] Suma indicadores con logicas opuestas: RSI (rebote) frente a EMA/MACD (seguir la tendencia).
- [ ] `BuyScoreThreshold = 1`: basta un indicador para comprar, lo que provoca exceso de operaciones.
- [ ] Metrica de acierto engañosa: un HOLD cuenta como acierto si el precio apenas se mueve. Acertar no equivale a ganar dinero.
- [ ] El stop-loss del backtest se evalua con el cierre de la vela, no con el minimo.
- [ ] Backtest sin validacion fuera de muestra y con un maximo de 1000 velas.
- [ ] La prediccion del "ML" se convierte a texto (`Contains("BUY")`) en lugar de usar el enum `PredictedDirection`.

### Menores

- [ ] "La posicion mas antigua" se ordena por `Guid` (`PositionRepository`), que no indica antiguedad.
- [ ] `PreferredExchange` se valida pero no se usa; los gateways `Paper` y `Binance` no hacen nada.
- [ ] `Stop` equivale a `Pause`; el estado `Completed` nunca se asigna.
- [ ] `MaxPositionSize` y `DefaultOrderSize` estan duplicados en `SimulationMode` y `TradingDecision`.
- [ ] No hay tests.

## 3. Arquitectura objetivo

Principio: **el mismo codigo para backtest, paper y real**. Solo cambian los adaptadores (reloj, fuente de datos y broker).

```
DOMAIN (puro, sin I/O)
  Indicators (funciones puras)
  IStrategy.Decide(MarketSnapshot, PortfolioState) -> TargetExposure
  RiskPolicy (tamano de posicion, stop, kill-switch)
  Portfolio (agregado: cash, posiciones, fees, PnL)
  FeeModel / SlippageModel

APPLICATION (casos de uso)
  RunTradingCycle · RunBacktest · GetPerformanceReport
  Puertos: IClock · ICandleFeed · IBroker · IPortfolioStore · IForecastModel (opcional)

INFRASTRUCTURE (adaptadores)
  Backtest: HistoricalCandleFeed + SimulatedClock + SimulatedBroker(fees)
  Paper:    BinanceCandleFeed + SystemClock + SimulatedBroker(fees)
  Live:     BinanceCandleFeed + SystemClock + BinanceBroker (primero en testnet)
  EF/Postgres · OnnxForecastModel · LLM (solo para explicar)
```

Criterios:

- **SRP:** separar senal (estrategia), riesgo (tamano de posicion) y ejecucion (broker). Hoy `IndicatorBasedTradingDecisionEngine` mezcla todo.
- **Logica de negocio en el dominio:** la estrategia y los indicadores salen de Infrastructure y se elimina la copia de Application.
- **Agregado `Portfolio`** con invariantes: no comprar sin saldo y no vender lo que no se tiene.
- **Ejecucion por evento de vela cerrada**, con un timeframe explicito y fijo.
- **OCP:** estrategias y brokers registrados por nombre (keyed services), en lugar de `if/else` en el registro de dependencias.
- **`IClock`** para tener backtests deterministas (sustituye `FixedTimestampUtc` / `FixedExecutionPrice`).
- **Metricas:** comparacion con comprar y mantener, Sharpe, Sortino, max drawdown, profit factor, costes pagados y numero de operaciones.

## 4. Hoja de ruta

### Fase 0 - Numeros reales
- [ ] Corregir la venta (bucle en `ExecuteSellAsync`).
- [ ] Modelo de comisiones y slippage en la simulacion y el backtest.
- [ ] Control de capital y efectivo (respetar `InitialCapital`).
- [ ] Referencia de comprar y mantener en el backtest.
- [ ] Unificar la configuracion duplicada.
- [ ] Proyecto de tests: indicadores, apertura y cierre de posiciones, comisiones.

### Fase 1 - Backtest fiable
- [ ] Descarga y almacenamiento de anos de velas historicas (paginando sobre el limite de 1000).
- [ ] Timeframe fijo y explicito; usar solo velas cerradas.
- [ ] Mismo codigo de estrategia para backtest, paper y live (puertos `IClock`, `ICandleFeed`, `IBroker`).
- [ ] Validacion walk-forward (ajuste y prueba en ventanas sucesivas).
- [ ] Metricas de riesgo y rentabilidad en lugar del "readiness score" basado en acierto.

### Fase 2 - Estrategias base
- [ ] Seguimiento de tendencia en velas diarias con ajuste por volatilidad.
- [ ] DCA (compras periodicas).
- [ ] Rebalanceo periodico (p. ej. 60 % BTC / 40 % stablecoin).
- [ ] Comparativa entre ellas y frente a comprar y mantener.

### Fase 3 - ML real (opcional, solo si la fase 2 deja margen)
- [ ] Pipeline en Python (LightGBM). Variables: retornos, volatilidad, volumen, funding, open interest.
- [ ] Objetivo: retorno **neto de costes**, o la volatilidad para dimensionar posiciones.
- [ ] Validacion cruzada sin fugas de datos entre entrenamiento y prueba.
- [ ] Exportar el modelo a ONNX y consumirlo desde .NET con un adaptador de `IForecastModel`.

### Fase 4 - Hacia dinero real
- [ ] Paper trading durante al menos 3 meses en Binance Testnet.
- [ ] Implementar `BinanceBroker` con claves seguras (Key Vault) y limites.
- [ ] Kill-switch (parada automatica) por max drawdown y limite de perdida diaria.
- [ ] Empezar con capital pequeno.

## 5. Registro de avances

| Fecha | Fase | Notas |
|---|---|---|
| 2026-12-19 | - | Revision inicial. Ninguna fase completada. |
