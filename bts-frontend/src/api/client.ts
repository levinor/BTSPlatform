import type {
  SimulationDto,
  TradeDto,
  PositionDto,
  PortfolioStatsDto,
  SignalPerformanceDto,
  HistoricalBacktestDto,
  SignalDto,
  MarketDataDto,
  SimulationStartRequest,
  HealthResponse,
} from '../types/api'

const BASE_URL = '/api/v1'

async function get<T>(path: string): Promise<T> {
  const res = await fetch(`${BASE_URL}${path}`)
  if (!res.ok) throw new Error(`${res.status} ${res.statusText} — ${path}`)
  return res.json() as Promise<T>
}

async function post<TBody, TResult>(path: string, body: TBody): Promise<TResult> {
  const res = await fetch(`${BASE_URL}${path}`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  })
  if (!res.ok) {
    const detail = await res.text()
    throw new Error(detail || `${res.status} ${res.statusText}`)
  }
  return res.json() as Promise<TResult>
}

// ─── Simulations ──────────────────────────────────────────────────────────────

export const api = {
  health: () => get<HealthResponse>('/health'),

  simulations: {
    list: () => get<SimulationDto[]>('/simulations'),
    get: (id: string) => get<SimulationDto>(`/simulations/${id}`),
    start: (req: SimulationStartRequest) =>
      post<SimulationStartRequest, SimulationDto>('/simulations', req),
  },

  trades: (id: string, limit = 200) =>
    get<TradeDto[]>(`/simulations/${id}/trades?limit=${limit}`),

  positions: (id: string) =>
    get<PositionDto[]>(`/simulations/${id}/positions`),

  portfolio: (id: string, currentMarketPrice?: number) => {
    const qs = currentMarketPrice != null ? `?currentMarketPrice=${currentMarketPrice}` : ''
    return get<PortfolioStatsDto>(`/simulations/${id}/portfolio${qs}`)
  },

  signals: (id: string, limit = 100) =>
    get<SignalDto[]>(`/simulations/${id}/signals?limit=${limit}`),

  signalPerformance: (
    id: string,
    options?: { limit?: number; lookaheadMinutes?: number; holdTolerancePercent?: number },
  ) => {
    const params = new URLSearchParams()
    if (options?.limit != null) params.set('limit', String(options.limit))
    if (options?.lookaheadMinutes != null) params.set('lookaheadMinutes', String(options.lookaheadMinutes))
    if (options?.holdTolerancePercent != null) params.set('holdTolerancePercent', String(options.holdTolerancePercent))

    const qs = params.toString()
    return get<SignalPerformanceDto>(`/simulations/${id}/signal-performance${qs ? `?${qs}` : ''}`)
  },

  backtestHistorical: (
    id: string,
    options?: {
      fromUtc?: string
      toUtc?: string
      lookaheadMinutes?: number
      holdTolerancePercent?: number
      maxCurvePoints?: number
      defaultOrderSize?: number
      maxPositionSize?: number
      stopLossPercent?: number
      takeProfitPercent?: number
    },
  ) => {
    const params = new URLSearchParams()
    if (options?.fromUtc) params.set('fromUtc', options.fromUtc)
    if (options?.toUtc) params.set('toUtc', options.toUtc)
    if (options?.lookaheadMinutes != null) params.set('lookaheadMinutes', String(options.lookaheadMinutes))
    if (options?.holdTolerancePercent != null) params.set('holdTolerancePercent', String(options.holdTolerancePercent))
    if (options?.maxCurvePoints != null) params.set('maxCurvePoints', String(options.maxCurvePoints))
    if (options?.defaultOrderSize != null) params.set('defaultOrderSize', String(options.defaultOrderSize))
    if (options?.maxPositionSize != null) params.set('maxPositionSize', String(options.maxPositionSize))
    if (options?.stopLossPercent != null) params.set('stopLossPercent', String(options.stopLossPercent))
    if (options?.takeProfitPercent != null) params.set('takeProfitPercent', String(options.takeProfitPercent))

    const qs = params.toString()
    return get<HistoricalBacktestDto>(`/simulations/${id}/backtest-historical${qs ? `?${qs}` : ''}`)
  },

  market: (id: string, limit = 500) =>
    get<MarketDataDto[]>(`/simulations/${id}/market?limit=${limit}`),
}
