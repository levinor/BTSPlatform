import type {
  SimulationDto,
  TradeDto,
  PositionDto,
  PortfolioStatsDto,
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

  market: (id: string, limit = 500) =>
    get<MarketDataDto[]>(`/simulations/${id}/market?limit=${limit}`),
}
