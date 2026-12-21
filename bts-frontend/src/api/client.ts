import type {
  SimulationDto,
  SimulationStatus,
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

function normalizeSimulationStatus(value: unknown): SimulationStatus {
  if (typeof value === 'string') {
    if (value === 'Pending' || value === 'Running' || value === 'Completed' || value === 'Failed' || value === 'Paused') {
      return value
    }
  }

  if (typeof value === 'number') {
    switch (value) {
      case 0: return 'Pending'
      case 1: return 'Running'
      case 2: return 'Completed'
      case 3: return 'Failed'
      case 4: return 'Paused'
      default: return 'Failed'
    }
  }

  return 'Failed'
}

function normalizeSimulation(sim: SimulationDto): SimulationDto {
  return {
    ...sim,
    status: normalizeSimulationStatus((sim as SimulationDto & { status: unknown }).status),
  }
}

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
    list: async () => {
      const data = await get<SimulationDto[]>('/simulations')
      return data.map(normalizeSimulation)
    },
    get: async (id: string) => {
      const data = await get<SimulationDto>(`/simulations/${id}`)
      return normalizeSimulation(data)
    },
    start: async (req: SimulationStartRequest) => {
      const data = await post<SimulationStartRequest, SimulationDto>('/simulations', req)
      return normalizeSimulation(data)
    },
    stop: async (id: string) => {
      const data = await post<Record<string, never>, SimulationDto>(`/simulations/${id}/stop`, {})
      return normalizeSimulation(data)
    },
    pause: async (id: string) => {
      const data = await post<Record<string, never>, SimulationDto>(`/simulations/${id}/pause`, {})
      return normalizeSimulation(data)
    },
    resume: async (id: string) => {
      const data = await post<Record<string, never>, SimulationDto>(`/simulations/${id}/resume`, {})
      return normalizeSimulation(data)
    },
    closePositions: async (id: string) => {
      const data = await post<Record<string, never>, SimulationDto>(`/simulations/${id}/close-positions`, {})
      return normalizeSimulation(data)
    },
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
      orderSizeFraction?: number
      maxExposureFraction?: number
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
    if (options?.orderSizeFraction != null) params.set('orderSizeFraction', String(options.orderSizeFraction))
    if (options?.maxExposureFraction != null) params.set('maxExposureFraction', String(options.maxExposureFraction))
    if (options?.stopLossPercent != null) params.set('stopLossPercent', String(options.stopLossPercent))
    if (options?.takeProfitPercent != null) params.set('takeProfitPercent', String(options.takeProfitPercent))

    const qs = params.toString()
    return get<HistoricalBacktestDto>(`/simulations/${id}/backtest-historical${qs ? `?${qs}` : ''}`)
  },

  market: (id: string, limit = 500) =>
    get<MarketDataDto[]>(`/simulations/${id}/market?limit=${limit}`),
}
