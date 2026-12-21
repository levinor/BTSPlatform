// ─── Enums ───────────────────────────────────────────────────────────────────

export type SimulationStatus = 'Pending' | 'Running' | 'Completed' | 'Failed' | 'Paused'
export type TradeType = 'Buy' | 'Sell'
export type TradeStatus = 'Open' | 'Closed'
export type PositionStatus = 'Open' | 'Closed'
export type SignalType = 'Buy' | 'Sell' | 'Hold'

// ─── DTOs ─────────────────────────────────────────────────────────────────────

export interface SimulationDto {
  id: string
  symbol: string
  initialCapital: number
  preferredExchange: string | null
  status: SimulationStatus
  createdUtc: string
  startedUtc: string | null
}

export interface TradeDto {
  id: string
  tradingSimulationId: string
  type: TradeType
  amount: number
  price: number
  timestamp: string
  status: TradeStatus
  fee: number
}

export interface PositionDto {
  id: string
  tradingSimulationId: string
  openPrice: number
  closePrice: number | null
  amount: number
  profitLoss: number
  status: PositionStatus
}

export interface PortfolioStatsDto {
  tradingSimulationId: string
  realizedPnl: number
  unrealizedPnl: number
  totalPnl: number
  roi: number
  totalPositions: number
  openPositions: number
  closedPositions: number
  winRate: number
  initialCapital: number
  cashBalance: number
  equity: number
  feesPaid: number
  marketPrice: number
}

export interface SignalPerformanceDto {
  tradingSimulationId: string
  lookaheadMinutes: number
  holdTolerancePercent: number
  evaluatedSignals: number
  correctSignals: number
  accuracy: number
  buySignals: number
  buyCorrect: number
  buyAccuracy: number
  sellSignals: number
  sellCorrect: number
  sellAccuracy: number
  holdSignals: number
  holdCorrect: number
  holdAccuracy: number
  averageMovePercent: number
}

export interface BacktestEquityPointDto {
  timestamp: string
  closePrice: number
  equity: number
}

export interface HistoricalBacktestDto {
  tradingSimulationId: string
  fromUtc: string
  toUtc: string
  totalCandles: number
  evaluatedSignals: number
  correctSignals: number
  accuracy: number
  buySignals: number
  buyCorrect: number
  buyAccuracy: number
  sellSignals: number
  sellCorrect: number
  sellAccuracy: number
  holdSignals: number
  holdCorrect: number
  holdAccuracy: number
  initialCapital: number
  finalEquity: number
  realizedPnl: number
  unrealizedPnl: number
  totalReturn: number
  maxDrawdown: number
  executedBuys: number
  executedSells: number
  openPositionAmount: number
  averageEntryPrice: number
  equityCurve: BacktestEquityPointDto[]
  readiness: BacktestReadinessDto
  totalFeesPaid: number
  buyAndHoldFinalEquity: number
  buyAndHoldReturn: number
  excessReturn: number
}

export interface BacktestReadinessDto {
  level: 'ReadyCandidate' | 'ShadowOnly' | 'NotReady'
  score: number
  strengths: string[]
  risks: string[]
  recommendation: string
}

export interface SignalDto {
  id: string
  tradingSimulationId: string
  signalType: SignalType
  reason: string
  timestamp: string
}

export interface MarketDataDto {
  id: string
  tradingSimulationId: string
  open: number
  high: number
  low: number
  close: number
  volume: number
  timestamp: string
}

export interface SimulationStartRequest {
  symbol: string
  initialCapital: number
  preferredExchange?: string
}

export interface HealthResponse {
  status: string
  timestampUtc: string
  service: string
}
