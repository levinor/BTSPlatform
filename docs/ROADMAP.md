# BTSPlatform - Revision tecnica y hoja de ruta

> Revision realizada el 2026-12-19. Las fases se marcan como completadas a medida que se cierran.

## 0. Estado: proyecto aparcado (2026-12-22)

El proyecto se aparca tras cerrar la fase 1.A. Todo lo hecho esta en `main` (PR #1, #2 y #3); la rama `feature/Phase1B` sale de `main` y solo contiene esta actualizacion de la hoja de ruta.

**Por que se aparca.** El objetivo era ganar dinero. La conclusion honesta es que un bot casero rara vez gana a comprar periodicamente y mantener (DCA), y el mejor resultado realista es una rentabilidad parecida a la de BTC con caidas menores, no mucho mas dinero. El propietario ya hace compras semanales de BTC, que cubren ese objetivo sin codigo. El esfuerzo pendiente (fases 1.B a 4) no compensa frente a otros proyectos.

**Si se retoma, este es el orden recomendado** (cambia el orden original, que dejaba la fase 2 para despues del frontend):

1. **1.B - Datos y medicion.** Plan acordado en la seccion 4, fase 1.
2. **Fase 2 adelantada - Estrategias base.** Antes del rediseño del frontend, porque decide si merece la pena seguir.
3. **Prueba de decision, con el criterio fijado ANTES de ver resultados.** Si en los periodos fuera de muestra del walk-forward la mejor estrategia no gana claramente a DCA y a comprar y mantener en rentabilidad ajustada al riesgo (Sharpe), con una caida maxima inferior a la mitad de la de comprar y mantener, **se abandona** y se sigue con DCA.
4. **1.C - Rediseño del frontend**, solo si la prueba se supera, sabiendo ya que merece la pena enseñar.
5. **Fase 4 - Dinero real**: paper de 1-2 meses para validar la parte tecnica y despues capital pequeño, subiendo por escalones.

**Expectativas.** Las estrategias de tendencia no suelen ganar a BTC en las subidas fuertes; su valor es esquivar parte de las grandes caidas (p. ej. la de mas del 75 % en 2022). Con un solo activo y unos 7 años de datos, el walk-forward reduce el riesgo de sobreajuste pero no lo elimina.

**Entorno para retomarlo.**
- Windows Smart App Control bloquea las DLL compiladas en local: no desactivarlo. El .NET (build, tests, `dotnet ef`) se ejecuta en Docker con `mcr.microsoft.com/dotnet/sdk:8.0`, copiando el repositorio sin `.git`, `bin`, `obj` ni `bts-frontend`.
- Tests contra PostgreSQL: levantar `postgres:16-alpine` con `POSTGRES_HOST_AUTH_METHOD=trust` y definir `BTS_TEST_POSTGRES` con una cadena de conexion sin `Database`. Sin la variable, los tests usan SQLite en memoria.
- Migraciones: `dotnet tool restore` y despues `dotnet ef ... --project BTSPlatform.Infrastructure --startup-project BTSPlatform.Infrastructure`, con `ConnectionStrings__Postgres` definida.
- El CI de GitHub Actions ejecuta los tests sobre PostgreSQL y compila el frontend en cada PR.
- Forma de trabajo usada: diseño aprobado antes de programar, implementacion con tests, revision independiente, correcciones y PR por bloque con Copilot como revisor.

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

- [x] **La simulacion no puede vender.** `SimulationTradeExecutionGateway.ExecuteSellAsync` hace un `while (true)` con `GetOldestOpenBySimulationAsync` sin guardar los cambios. En la segunda vuelta recibe la misma posicion, ya cerrada en memoria, y `Close()` lanza una excepcion. El ciclo falla y nunca se ejecutan las ventas, el stop-loss ni el take-profit.
- [x] **Sin comisiones ni slippage** en la simulacion ni en el backtest (`BinanceExchangeProvider` define 0.001, pero nadie lo usa).
- [x] **Se ignora `InitialCapital`** en la simulacion en vivo: compra 0,1 BTC por orden sin comprobar el efectivo disponible.
- [x] **El backtest no prueba la estrategia que corre en vivo**: no incluye el componente "ML" y tiene sus propios indicadores copiados y pegados.
- [x] **El timeframe de las velas depende del rango pedido** (`BinanceMarketDataProvider.ResolveInterval`): 30 dias dan velas de 1 h, 7 dias de 15 min y menos de 6 h de 1 min.

### Importantes

- [x] Ciclo cada 5 s con velas de 1 h: compra repetida cada 5 s hasta llenar `MaxPositionSize`.
- [x] Usa la vela que aun no ha cerrado y anade el precio actual como si fuera una vela mas.
- [ ] Suma indicadores con logicas opuestas: RSI (rebote) frente a EMA/MACD (seguir la tendencia).
- [ ] `BuyScoreThreshold = 1`: basta un indicador para comprar, lo que provoca exceso de operaciones.
- [ ] Metrica de acierto engañosa: un HOLD cuenta como acierto si el precio apenas se mueve. Acertar no equivale a ganar dinero.
- [x] El stop-loss del backtest se evalua con el cierre de la vela, no con el minimo.
- [ ] Backtest sin validacion fuera de muestra y con un maximo de 1000 velas.
- [x] La prediccion del "ML" se convierte a texto (`Contains("BUY")`) en lugar de usar el enum `PredictedDirection`.

### Menores

- [x] "La posicion mas antigua" se ordena por `Guid` (`PositionRepository`), que no indica antiguedad.
- [x] `PreferredExchange` se valida pero no se usa; los gateways `Paper` y `Binance` no hacen nada.
- [ ] `Stop` equivale a `Pause`; el estado `Completed` nunca se asigna.
- [x] `MaxPositionSize` y `DefaultOrderSize` estan duplicados en `SimulationMode` y `TradingDecision`.
- [x] No hay tests.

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
- [x] Corregir la venta (bucle en `ExecuteSellAsync`).
- [x] Modelo de comisiones y slippage en la simulacion y el backtest.
- [x] Control de capital y efectivo (respetar `InitialCapital`).
- [x] Referencia de comprar y mantener en el backtest.
- [x] Unificar la configuracion duplicada.
- [x] Proyecto de tests: indicadores, apertura y cierre de posiciones, comisiones.

### Fase 1 - Backtest fiable
Plan de 1.B (aprobado el 2026-12-22, sin empezar):

- [ ] Descarga y almacenamiento de anos de velas historicas (paginando sobre el limite de 1000).
  - Tabla comun `candles` (par + timeframe + hora de apertura como clave), solo velas cerradas, preparada para varios pares (BTC/USDT y ETH/USDT como minimo).
  - Carga inicial al arrancar desde 2019-01-01 (BTC/USDT 4h: unas 17.500 velas, ~18 peticiones). Lectura con relleno automatico: si falta un tramo se descarga de Binance y se guarda.
  - Simulacion en vivo y backtest leen de la misma tabla. Eliminar la tabla `market_data` por simulacion; el grafico de mercado lee de la tabla comun.
  - El backtest informa de los huecos de velas del periodo.
  - Revisar el limite `MaxCandlesPerBacktest` (25.000) cuando los datos vengan de la base de datos.
- [ ] Una sola fuente de datos: Binance. Eliminar `IMarketDataProvider` y los proveedores Stub y CoinGecko; actualizar `docker-compose.yml`, `infra/main.bicep` e `infra/DEPLOYMENT.md`.
- [x] Timeframe fijo y explicito; usar solo velas cerradas. (1.A: 4h configurable)
- [x] Mismo codigo de estrategia para backtest, paper y live (puertos `IClock`, `ICandleFeed`, `IBroker`).
- [ ] Validacion walk-forward (ajuste y prueba en ventanas sucesivas).
  - Ventanas por defecto: 2 años de ajuste, 6 meses de prueba, avance de 6 meses (unas 10 ventanas desde 2019). Configurable.
  - Modo parametros fijos (consistencia entre epocas) y modo optimizado (rejilla pequeña de 50-100 combinaciones elegida por Sharpe en el ajuste y medida en la prueba). Comparar dentro y fuera de muestra para detectar sobreajuste.
- [ ] Metricas de riesgo y rentabilidad en lugar del "readiness score" basado en acierto.
  - Para la estrategia y para cada referencia: CAGR, rentabilidad total, volatilidad anual, Sharpe y Sortino (tipo libre de riesgo 0 %), Calmar, caida maxima y tiempo de recuperacion, operaciones completas, porcentaje ganador, profit factor, ganancia y perdida media, tiempo invertido, comisiones sobre capital.
  - Referencias en todos los informes: comprar y mantener, DCA y 60/40 rebalanceado mensualmente.
  - Veredicto "No usar" / "Solo paper" / "Candidato" basado en: gana a las referencias ajustado al riesgo, consistencia en el walk-forward y caida maxima aceptable.
  - Eliminar la "precision" de las senales (aciertos a X minutos), el endpoint `signal-performance`, `BacktestReadinessOptions` y los parametros `LookaheadMinutes` / `HoldTolerancePercent`. Con ello desaparece tambien el pendiente de la PR #3: `GetSignalPerformance` usa el proveedor de datos configurable en lugar de las velas de Binance.
- [ ] Frontend minimo en 1.B: que compile sin los campos eliminados y muestre las metricas nuevas y el walk-forward de forma basica. El rediseño completo es 1.C.
- [ ] Rediseño completo del frontend: una vista principal muy simple que permita saber si va bien sin conocimientos de trading (p. ej. "vas ganando/perdiendo frente a simplemente mantener BTC"), y pestañas con datos avanzados (alcance a definir).
- [ ] Pendientes heredados de la fase 0:
  - [x] Un unico `IClock` y una unica fuente de precio para el motor de decision y el gateway (hoy cada uno pide el precio por su cuenta).
  - [ ] El frontend envia valores por defecto fijos para el backtest que pisan la configuracion del servidor.
  - [x] Mover la orquestacion del ciclo y `TradingDecisionOptions` a Application.
  - [x] Traducir `ArgumentException` a 400 en la API.
  - [x] Comprobar al arrancar que `Fees:DefaultExchange` esta registrado.
  - [ ] Mensaje claro cuando el capital es tan pequeno que no supera `MinOrderNotional`.
  - [ ] Margen de 3e-8 en `Buy` que deja "polvo" en importes redondos (cosmetico).
  - [x] CI en GitHub Actions que ejecute los tests (incluidos los de PostgreSQL con `BTS_TEST_POSTGRES`).
  - [x] (Revision de Copilot en la PR #1) La vela en curso se guarda en el primer sondeo y no se actualiza (`SimulatedTradingEngine.PersistNewMarketDataAsync`): cierre, maximo, minimo y volumen quedan congelados. Se resuelve con la ingesta de solo velas cerradas.
  - [ ] (Revision de Copilot en la PR #1) Dashboard: los botones Pausar/Reanudar/Cerrar estan dentro del `<button>` de la tarjeta (HTML invalido, mala accesibilidad). Se resuelve en el rediseño del frontend.

### Fase 2 - Estrategias base (adelantar a justo despues de 1.B)
- [ ] Seguimiento de tendencia en velas diarias con ajuste por volatilidad: dentro cuando el precio esta por encima de su media larga (100-200 dias) o el ultimo año es positivo; tamaño de la posicion inverso a la volatilidad; pocas operaciones al año.
- [ ] Probarla con walk-forward en BTC/USDT y ETH/USDT (mas operaciones independientes, evidencia antes). Las criptomonedas estan muy correlacionadas, asi que diversifican poco.
- [ ] Sustituir o mantener `IndicatorScoreStrategy` (RSI + EMA + MACD en 4h) segun la comparativa: opera mucho y su evidencia es debil.
- [ ] DCA (compras periodicas).
- [ ] Rebalanceo periodico (p. ej. 60 % BTC / 40 % stablecoin).
- [ ] Comparativa entre ellas y frente a comprar y mantener.

### Fase 3 - ML real (opcional, solo si la fase 2 deja margen)
- [ ] Pipeline en Python (LightGBM). Variables: retornos, volatilidad, volumen, funding, open interest.
- [ ] Objetivo: retorno **neto de costes**, o la volatilidad para dimensionar posiciones.
- [ ] Validacion cruzada sin fugas de datos entre entrenamiento y prueba.
- [ ] Exportar el modelo a ONNX y consumirlo desde .NET con un adaptador de `IForecastModel`.

### Fase 4 - Hacia dinero real
- [ ] Paper trading de 1-2 meses en Binance Testnet. Sirve para validar la parte tecnica (ordenes, comisiones reales, caidas del servicio), no la rentabilidad, que se demuestra con el walk-forward.
- [ ] Implementar `BinanceBroker` con claves seguras (Key Vault) y limites. Claves de API **sin permiso de retirada**; no dejar en el exchange mas de lo necesario.
- [ ] Kill-switch (parada automatica) por max drawdown y limite de perdida diaria.
- [ ] Empezar con capital pequeno (una cantidad que se pueda perder entera) y subir por escalones si los resultados siguen a lo esperado. Revision mensual frente al backtest.
- [ ] Fiscalidad: en España cada venta es una ganancia o perdida patrimonial; una estrategia con muchas operaciones complica la declaracion. Consultar con un asesor.

### Otros pendientes menores
- [ ] La tarjeta "Last candle close" de la vista de mercado muestra el cierre de la ultima vela; añadir un precio en directo en 1.C.
- [ ] El chunk principal del frontend supera 500 kB (aviso de Vite); dividirlo en 1.C.

## 5. Registro de avances

| Fecha | Fase | Notas |
|---|---|---|
| 2026-12-19 | - | Revision inicial. Ninguna fase completada. |
| 2026-12-21 | 0 | Fase 0 implementada en `feature/Phase0`: agregado con cash, comisiones (0,1 %) y slippage (0,05 %), `RiskPolicy` (25 % por compra, exposicion maxima 100 %, una compra por vela), venta corregida, concurrencia optimista (409), backtest con la misma contabilidad y comparativa con comprar y mantener. 65 tests en verde con SQLite y PostgreSQL 16; migracion verificada con datos antiguos. Dos rondas de revision independiente superadas. El .NET se ejecuta en Docker porque Smart App Control bloquea las DLL compiladas en local. |
| 2026-12-21 | 1.0 | CI: tests contra PostgreSQL real y build del frontend en cada PR (PR #2). |
| 2026-12-21 | 1.A | Motor unico (`TradingCycleEngine`) para simulacion en vivo y backtest: estrategia pura en el dominio (`IndicatorScoreStrategy`), una decision por vela cerrada de 4h, stops en cada tick en vivo y con minimo/maximo de la vela en backtest. Eliminado el falso ML (incluida la tabla `predictions`) y las simulaciones antiguas. Puertos `IClock`, `ICandleFeed`, `IBroker`. Test de equivalencia vivo = backtest (operaciones, comisiones y curva de equity vela a vela). Tras la revision independiente: una vela solo se da por cerrada si ya lo estaba al descargarla, un gap por encima del take-profit se ejecuta como take-profit, no se decide sobre velas cerradas hace mas de 15 min, los stops siguen funcionando si fallan las velas, solo los errores de entrada devuelven 400 y `toUtc` es un limite estricto del backtest. Revision de Copilot en la PR #3: 10 de 11 corregidos (timeout HTTP sin saltarse los stops, cartera valorada con el precio de Binance, precio con slippage en la senal, limites del backtest, busqueda binaria, etiquetas del frontend); el rendimiento de senales pasa a 1.B. 120 tests en verde con SQLite y PostgreSQL. |
| 2026-12-22 | - | Proyecto aparcado tras cerrar 1.A. Plan de 1.B aprobado y documentado, orden recomendado para retomarlo (1.B, fase 2, prueba de decision, 1.C, fase 4) y criterio de abandono fijado de antemano. Ver seccion 0. |
