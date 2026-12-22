import { useState, useEffect } from 'react'
import { useParams } from 'react-router-dom'
import {
  ResponsiveContainer,
  Tooltip,
  PieChart,
  Pie,
  Cell,
  LineChart,
  Line,
  CartesianGrid,
  XAxis,
  YAxis,
} from 'recharts'
import { api } from '../api/client'
import type { HistoricalBacktestDto, PortfolioStatsDto, PositionDto, SignalPerformanceDto } from '../types/api'
import { PageHeader } from '../components/PageHeader'
import { LoadingPane, ErrorPane, Spinner } from '../components/Feedback'
import { StatCard, PnlCell } from '../components/DataDisplay'
import clsx from 'clsx'

const PIE_COLORS = ['#10b981', '#f43f5e', '#0ea5e9']

function RoiGauge({ roi }: { roi: number }) {
  const pct  = Math.min(100, Math.max(0, (roi + 100) / 2))
  const color = roi >= 0 ? 'stroke-emerald-400' : 'stroke-rose-400'
  const r  = 40
  const cx = 60
  const cy = 60
  const circumference = 2 * Math.PI * r
  const offset = circumference * (1 - pct / 100)

  return (
    <div className="flex flex-col items-center">
      <svg width={120} height={120} viewBox="0 0 120 120">
        <circle cx={cx} cy={cy} r={r} fill="none" stroke="#334155" strokeWidth={8} />
        <circle
          cx={cx} cy={cy} r={r}
          fill="none"
          strokeWidth={8}
          strokeDasharray={circumference}
          strokeDashoffset={offset}
          strokeLinecap="round"
          className={color}
          transform={`rotate(-90 ${cx} ${cy})`}
        />
        <text x={cx} y={cy + 5} textAnchor="middle" fill={roi >= 0 ? '#10b981' : '#f43f5e'} fontSize={16} fontFamily="monospace" fontWeight={600}>
          {roi >= 0 ? '+' : ''}{roi.toFixed(1)}%
        </text>
      </svg>
      <p className="text-xs text-slate-500 -mt-1">Return on Investment</p>
    </div>
  )
}

function WinRateBar({ winRate }: { winRate: number }) {
  const pct = (winRate * 100)
  return (
    <div className="mt-2">
      <div className="flex justify-between text-xs mb-1">
        <span className="text-slate-400">Win Rate</span>
        <span className={clsx('font-mono', pct >= 50 ? 'text-emerald-400' : 'text-rose-400')}>{pct.toFixed(1)}%</span>
      </div>
      <div className="h-2 bg-surface-700 rounded-full overflow-hidden">
        <div
          className={clsx('h-full rounded-full transition-all', pct >= 50 ? 'bg-emerald-500' : 'bg-rose-500')}
          style={{ width: `${pct}%` }}
        />
      </div>
    </div>
  )
}

function AccuracyBar({ label, accuracy, hit, total }: { label: string; accuracy: number; hit: number; total: number }) {
  const pct = accuracy * 100
  return (
    <div>
      <div className="flex justify-between text-xs mb-1">
        <span className="text-slate-400">{label}</span>
        <span className={clsx('font-mono', pct >= 50 ? 'text-emerald-400' : 'text-rose-400')}>
          {total === 0 ? 'N/A' : `${pct.toFixed(1)}%`} ({hit}/{total})
        </span>
      </div>
      <div className="h-2 bg-surface-700 rounded-full overflow-hidden">
        <div
          className={clsx('h-full rounded-full transition-all', pct >= 50 ? 'bg-emerald-500' : 'bg-rose-500')}
          style={{ width: `${Math.max(0, Math.min(100, pct))}%` }}
        />
      </div>
    </div>
  )
}

function ReadinessBadge({ level, score }: { level: 'ReadyCandidate' | 'ShadowOnly' | 'NotReady'; score: number }) {
  const styles = {
    ReadyCandidate: 'bg-emerald-500/15 text-emerald-300 border-emerald-500/40',
    ShadowOnly: 'bg-amber-500/15 text-amber-300 border-amber-500/40',
    NotReady: 'bg-rose-500/15 text-rose-300 border-rose-500/40',
  }[level]

  const label = {
    ReadyCandidate: 'READY CANDIDATE',
    ShadowOnly: 'SHADOW ONLY',
    NotReady: 'NOT READY',
  }[level]

  return (
    <div className={clsx('inline-flex items-center gap-2 px-3 py-1.5 rounded-full border text-xs font-semibold tracking-wide', styles)}>
      <span className="w-2 h-2 rounded-full bg-current" />
      <span>{label}</span>
      <span className="font-mono opacity-90">{score}/100</span>
    </div>
  )
}

export function Portfolio() {
  const { id } = useParams<{ id: string }>()
  const [stats, setStats] = useState<PortfolioStatsDto | null>(null)
  const [signalPerf, setSignalPerf] = useState<SignalPerformanceDto | null>(null)
  const [backtest, setBacktest] = useState<HistoricalBacktestDto | null>(null)
  const [positions, setPositions] = useState<PositionDto[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)
  const [priceInput, setPriceInput] = useState('')
  const [lookaheadInput, setLookaheadInput] = useState('60')
  const [holdToleranceInput, setHoldToleranceInput] = useState('0.5')
  const [backtestDaysInput, setBacktestDaysInput] = useState('30')
  const [backtestLookaheadInput, setBacktestLookaheadInput] = useState('240')
  const [backtestOrderSizeInput, setBacktestOrderSizeInput] = useState('25')
  const [backtestMaxPositionInput, setBacktestMaxPositionInput] = useState('100')
  const [backtestStopInput, setBacktestStopInput] = useState('2')
  const [backtestTakeInput, setBacktestTakeInput] = useState('4')
  const [refreshing, setRefreshing] = useState(false)

  async function loadStats(price?: number) {
    if (!id) return
    setRefreshing(true)

    const lookaheadMinutes = Number.isFinite(Number(lookaheadInput))
      ? Math.max(1, Math.round(Number(lookaheadInput)))
      : 60
    const holdTolerancePercentValue = Number.isFinite(Number(holdToleranceInput))
      ? Math.max(0, Number(holdToleranceInput) / 100)
      : 0.005
    const backtestDays = Number.isFinite(Number(backtestDaysInput))
      ? Math.max(1, Math.round(Number(backtestDaysInput)))
      : 30
    const backtestLookaheadMinutes = Number.isFinite(Number(backtestLookaheadInput))
      ? Math.max(1, Math.round(Number(backtestLookaheadInput)))
      : 240
    const backtestOrderSize = Number.isFinite(Number(backtestOrderSizeInput))
      ? Math.min(1, Math.max(0.01, Number(backtestOrderSizeInput) / 100))
      : 0.25
    const backtestMaxPosition = Number.isFinite(Number(backtestMaxPositionInput))
      ? Math.min(1, Math.max(0.01, Number(backtestMaxPositionInput) / 100))
      : 1.0
    const backtestStop = Number.isFinite(Number(backtestStopInput))
      ? Math.min(0.99, Math.max(0.0001, Number(backtestStopInput) / 100))
      : 0.02
    const backtestTake = Number.isFinite(Number(backtestTakeInput))
      ? Math.min(0.99, Math.max(0.0001, Number(backtestTakeInput) / 100))
      : 0.04

    const now = new Date()
    const from = new Date(now)
    from.setUTCDate(now.getUTCDate() - backtestDays)

    // Each panel loads independently: a slow or failing analysis (signal performance, backtest)
    // never hides the portfolio and positions, which are the cheap, essential part.
    const failures: string[] = []
    const track = <T,>(label: string, request: Promise<T>, apply: (value: T) => void) =>
      request.then(apply, (ex: unknown) => {
        failures.push(`${label}: ${ex instanceof Error ? ex.message : 'failed to load'}`)
      })

    setError(null)
    await Promise.all([
      track('Portfolio', api.portfolio(id, price), setStats),
      track('Positions', api.positions(id), setPositions),
      track('Signal performance', api.signalPerformance(id, {
        limit: 200,
        lookaheadMinutes,
        holdTolerancePercent: holdTolerancePercentValue,
      }), setSignalPerf),
      track('Backtest', api.backtestHistorical(id, {
        fromUtc: from.toISOString(),
        toUtc: now.toISOString(),
        lookaheadMinutes: backtestLookaheadMinutes,
        holdTolerancePercent: holdTolerancePercentValue,
        maxCurvePoints: 220,
        orderSizeFraction: backtestOrderSize,
        maxExposureFraction: backtestMaxPosition,
        stopLossPercent: backtestStop,
        takeProfitPercent: backtestTake,
      }), setBacktest),
    ])

    if (failures.length > 0) {
      setError(failures.join(' · '))
    }
    setRefreshing(false)
  }

  useEffect(() => {
    setLoading(true)
    setError(null)
    loadStats().finally(() => setLoading(false))
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [id])

  const pieData = stats
    ? [
        { name: 'Wins',  value: Math.round(stats.closedPositions * stats.winRate) },
        { name: 'Losses', value: stats.closedPositions - Math.round(stats.closedPositions * stats.winRate) },
        { name: 'Open',  value: stats.openPositions },
      ]
    : []

  return (
    <div className="p-8">
      <PageHeader
        title="Portfolio Performance"
        subtitle={`Simulation ${id?.slice(0, 8)}…`}
        actions={
          <div className="flex flex-wrap items-center justify-end gap-2">
            <input
              className="bg-surface-800 border border-slate-700 rounded-lg px-3 py-1.5 text-xs text-white font-mono w-36 focus:outline-none focus:border-brand-500"
              placeholder="Current price…"
              value={priceInput}
              onChange={e => setPriceInput(e.target.value)}
            />
            <input
              className="bg-surface-800 border border-slate-700 rounded-lg px-3 py-1.5 text-xs text-white font-mono w-32 focus:outline-none focus:border-brand-500"
              placeholder="Lookahead min"
              value={lookaheadInput}
              onChange={e => setLookaheadInput(e.target.value)}
            />
            <input
              className="bg-surface-800 border border-slate-700 rounded-lg px-3 py-1.5 text-xs text-white font-mono w-32 focus:outline-none focus:border-brand-500"
              placeholder="Hold tol %"
              value={holdToleranceInput}
              onChange={e => setHoldToleranceInput(e.target.value)}
            />
            <input
              className="bg-surface-800 border border-slate-700 rounded-lg px-3 py-1.5 text-xs text-white font-mono w-28 focus:outline-none focus:border-brand-500"
              placeholder="BT days"
              value={backtestDaysInput}
              onChange={e => setBacktestDaysInput(e.target.value)}
            />
            <input
              className="bg-surface-800 border border-slate-700 rounded-lg px-3 py-1.5 text-xs text-white font-mono w-28 focus:outline-none focus:border-brand-500"
              placeholder="BT lookahead"
              value={backtestLookaheadInput}
              onChange={e => setBacktestLookaheadInput(e.target.value)}
            />
            <input
              className="bg-surface-800 border border-slate-700 rounded-lg px-3 py-1.5 text-xs text-white font-mono w-24 focus:outline-none focus:border-brand-500"
              placeholder="BT size %"
              value={backtestOrderSizeInput}
              onChange={e => setBacktestOrderSizeInput(e.target.value)}
            />
            <input
              className="bg-surface-800 border border-slate-700 rounded-lg px-3 py-1.5 text-xs text-white font-mono w-24 focus:outline-none focus:border-brand-500"
              placeholder="BT max %"
              value={backtestMaxPositionInput}
              onChange={e => setBacktestMaxPositionInput(e.target.value)}
            />
            <input
              className="bg-surface-800 border border-slate-700 rounded-lg px-3 py-1.5 text-xs text-white font-mono w-24 focus:outline-none focus:border-brand-500"
              placeholder="Stop %"
              value={backtestStopInput}
              onChange={e => setBacktestStopInput(e.target.value)}
            />
            <input
              className="bg-surface-800 border border-slate-700 rounded-lg px-3 py-1.5 text-xs text-white font-mono w-24 focus:outline-none focus:border-brand-500"
              placeholder="Take %"
              value={backtestTakeInput}
              onChange={e => setBacktestTakeInput(e.target.value)}
            />
            <button
              onClick={() => loadStats(priceInput ? +priceInput : undefined)}
              disabled={refreshing}
              className="flex items-center gap-1.5 px-3 py-1.5 rounded-lg bg-brand-500/20 hover:bg-brand-500/30 border border-brand-500/30 text-xs text-brand-400 transition disabled:opacity-50"
            >
              {refreshing ? <Spinner size="sm" /> : (
                <svg className="w-3.5 h-3.5" fill="none" viewBox="0 0 24 24" stroke="currentColor" strokeWidth={2}>
                  <path strokeLinecap="round" strokeLinejoin="round" d="M4 4v5h.582m15.356 2A8.001 8.001 0 004.582 9m0 0H9m11 11v-5h-.581m0 0a8.003 8.003 0 01-15.357-2m15.357 2H15" />
                </svg>
              )}
              Refresh
            </button>
          </div>
        }
      />

      {loading ? (
        <LoadingPane />
      ) : !stats && error ? (
        <ErrorPane message={error} />
      ) : stats ? (
        <>
          {/* Partial failure: what loaded stays visible, the rest is reported here. */}
          {error && (
            <div role="alert" className="mb-6 rounded-lg border border-rose-500/30 bg-rose-500/10 px-4 py-2 text-sm text-rose-400">
              {error}
            </div>
          )}
          {/* KPI row */}
          <div className="grid grid-cols-2 lg:grid-cols-4 gap-4 mb-6">
            <StatCard
              label="Total P&L"
              value={<PnlCell value={stats.totalPnl} />}
              sub={`Realized: $${stats.realizedPnl.toFixed(2)}`}
              accent={stats.totalPnl >= 0 ? 'green' : 'red'}
            />
            <StatCard
              label="Unrealized P&L"
              value={<PnlCell value={stats.unrealizedPnl} />}
              sub={`${stats.openPositions} open positions`}
              accent={stats.unrealizedPnl >= 0 ? 'green' : 'red'}
            />
            <StatCard
              label="Total Positions"
              value={<span className="text-white">{stats.totalPositions}</span>}
              sub={`${stats.openPositions} open / ${stats.closedPositions} closed`}
              accent="blue"
            />
            <StatCard
              label="Win Rate"
              value={<span className={stats.winRate >= 0.5 ? 'text-emerald-400' : 'text-rose-400'}>{(stats.winRate * 100).toFixed(1)}%</span>}
              sub={`${Math.round(stats.closedPositions * stats.winRate)} wins`}
              accent={stats.winRate >= 0.5 ? 'green' : 'red'}
            />
          </div>

          {signalPerf && (
            <>
              <div className="grid grid-cols-2 lg:grid-cols-4 gap-4 mb-6">
                <StatCard
                  label="Signal Accuracy"
                  value={
                    <span className={signalPerf.accuracy >= 0.5 ? 'text-emerald-400' : 'text-rose-400'}>
                      {(signalPerf.accuracy * 100).toFixed(1)}%
                    </span>
                  }
                  sub={`${signalPerf.correctSignals}/${signalPerf.evaluatedSignals} correct`}
                  accent={signalPerf.accuracy >= 0.5 ? 'green' : 'red'}
                />
                <StatCard
                  label="Evaluated Signals"
                  value={<span className="text-white">{signalPerf.evaluatedSignals}</span>}
                  sub={`Window ${signalPerf.lookaheadMinutes}m`}
                  accent="blue"
                />
                <StatCard
                  label="Hold Tolerance"
                  value={<span className="text-white">{(signalPerf.holdTolerancePercent * 100).toFixed(2)}%</span>}
                  sub="Flat-move threshold"
                  accent="amber"
                />
                <StatCard
                  label="Avg Move In Window"
                  value={
                    <span className={signalPerf.averageMovePercent >= 0 ? 'text-emerald-400' : 'text-rose-400'}>
                      {`${signalPerf.averageMovePercent >= 0 ? '+' : ''}${(signalPerf.averageMovePercent * 100).toFixed(2)}%`}
                    </span>
                  }
                  sub="Signal timestamp to lookahead"
                  accent={signalPerf.averageMovePercent >= 0 ? 'green' : 'red'}
                />
              </div>

              <div className="card mb-6">
                <p className="text-xs font-medium text-slate-400 mb-4">Accuracy By Signal Type</p>
                <div className="space-y-4">
                  <AccuracyBar
                    label="BUY"
                    accuracy={signalPerf.buyAccuracy}
                    hit={signalPerf.buyCorrect}
                    total={signalPerf.buySignals}
                  />
                  <AccuracyBar
                    label="SELL"
                    accuracy={signalPerf.sellAccuracy}
                    hit={signalPerf.sellCorrect}
                    total={signalPerf.sellSignals}
                  />
                  <AccuracyBar
                    label="HOLD"
                    accuracy={signalPerf.holdAccuracy}
                    hit={signalPerf.holdCorrect}
                    total={signalPerf.holdSignals}
                  />
                </div>
              </div>
            </>
          )}

          {backtest && (
            <>
              <div className="grid grid-cols-2 lg:grid-cols-4 gap-4 mb-6">
                <StatCard
                  label="Backtest Return"
                  value={
                    <span className={backtest.totalReturn >= 0 ? 'text-emerald-400' : 'text-rose-400'}>
                      {`${backtest.totalReturn >= 0 ? '+' : ''}${(backtest.totalReturn * 100).toFixed(2)}%`}
                    </span>
                  }
                  sub={`Final equity $${backtest.finalEquity.toFixed(2)}`}
                  accent={backtest.totalReturn >= 0 ? 'green' : 'red'}
                />
                <StatCard
                  label="Max Drawdown"
                  value={<span className="text-amber-400">{`${(backtest.maxDrawdown * 100).toFixed(2)}%`}</span>}
                  sub="Peak-to-trough"
                  accent="amber"
                />
                <StatCard
                  label="Executed Trades"
                  value={<span className="text-white">{backtest.executedBuys + backtest.executedSells}</span>}
                  sub={`${backtest.executedBuys} buys / ${backtest.executedSells} sells`}
                  accent="blue"
                />
                <StatCard
                  label="Backtest Accuracy"
                  value={
                    <span className={backtest.accuracy >= 0.5 ? 'text-emerald-400' : 'text-rose-400'}>
                      {(backtest.accuracy * 100).toFixed(1)}%
                    </span>
                  }
                  sub={`${backtest.correctSignals}/${backtest.evaluatedSignals} windows`}
                  accent={backtest.accuracy >= 0.5 ? 'green' : 'red'}
                />
              </div>

              <div className="card mb-6">
                <div className="flex flex-wrap items-center justify-between gap-3 mb-4">
                  <p className="text-xs font-medium text-slate-400">Production Readiness</p>
                  <ReadinessBadge level={backtest.readiness.level} score={backtest.readiness.score} />
                </div>
                <p className="text-sm text-slate-300 mb-4">{backtest.readiness.recommendation}</p>
                <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                  <div>
                    <p className="text-xs text-emerald-300 mb-2">Strengths</p>
                    <div className="space-y-2">
                      {backtest.readiness.strengths.length === 0 ? (
                        <p className="text-xs text-slate-500">No strengths detected yet.</p>
                      ) : (
                        backtest.readiness.strengths.map(item => (
                          <p key={item} className="text-xs text-slate-300">- {item}</p>
                        ))
                      )}
                    </div>
                  </div>
                  <div>
                    <p className="text-xs text-rose-300 mb-2">Risks</p>
                    <div className="space-y-2">
                      {backtest.readiness.risks.length === 0 ? (
                        <p className="text-xs text-slate-500">No immediate risks detected.</p>
                      ) : (
                        backtest.readiness.risks.map(item => (
                          <p key={item} className="text-xs text-slate-300">- {item}</p>
                        ))
                      )}
                    </div>
                  </div>
                </div>
              </div>

              <div className="card mb-6">
                <p className="text-xs font-medium text-slate-400 mb-4">Historical Backtest Equity Curve</p>
                <ResponsiveContainer width="100%" height={220}>
                  <LineChart data={backtest.equityCurve} margin={{ top: 4, right: 8, left: 0, bottom: 4 }}>
                    <CartesianGrid strokeDasharray="3 3" stroke="#334155" vertical={false} />
                    <XAxis
                      dataKey="timestamp"
                      tick={{ fill: '#64748b', fontSize: 10 }}
                      tickFormatter={(v: string) => new Date(v).toLocaleDateString(undefined, { month: 'short', day: 'numeric' })}
                      tickLine={false}
                      axisLine={false}
                    />
                    <YAxis
                      tick={{ fill: '#64748b', fontSize: 10 }}
                      tickFormatter={(v: number) => `$${Math.round(v).toLocaleString()}`}
                      tickLine={false}
                      axisLine={false}
                      width={72}
                      domain={['auto', 'auto']}
                    />
                    <Tooltip
                      contentStyle={{ backgroundColor: '#1e293b', border: '1px solid #334155', borderRadius: 8, fontSize: 11 }}
                      itemStyle={{ color: '#cbd5e1' }}
                      formatter={(value: number, name: string) => [
                        name === 'equity' ? `$${value.toFixed(2)}` : value.toFixed(2),
                        name === 'equity' ? 'Equity' : 'Close',
                      ]}
                      labelFormatter={(v: string) => new Date(v).toLocaleString()}
                    />
                    <Line type="monotone" dataKey="equity" stroke="#22c55e" strokeWidth={2} dot={false} />
                    <Line type="monotone" dataKey="closePrice" stroke="#0ea5e9" strokeWidth={1} dot={false} strokeDasharray="4 2" />
                  </LineChart>
                </ResponsiveContainer>
              </div>
            </>
          )}

          {/* ROI gauge + Pie + Win rate */}
          <div className="grid grid-cols-1 md:grid-cols-3 gap-4 mb-6">
            <div className="card flex items-center justify-center py-6">
              <RoiGauge roi={stats.roi} />
            </div>
            <div className="card flex flex-col items-center justify-center py-4">
              <p className="text-xs text-slate-400 mb-3 self-start">Position Mix</p>
              <ResponsiveContainer width="100%" height={120}>
                <PieChart>
                  <Pie data={pieData} cx="50%" cy="50%" innerRadius={32} outerRadius={50} paddingAngle={3} dataKey="value">
                    {pieData.map((_, idx) => (
                      <Cell key={idx} fill={PIE_COLORS[idx]} stroke="transparent" />
                    ))}
                  </Pie>
                  <Tooltip
                    contentStyle={{ backgroundColor: '#1e293b', border: '1px solid #334155', borderRadius: 8, fontSize: 11 }}
                    itemStyle={{ color: '#cbd5e1' }}
                  />
                </PieChart>
              </ResponsiveContainer>
              <div className="flex gap-4 mt-1">
                {pieData.map((d, i) => (
                  <div key={d.name} className="flex items-center gap-1.5 text-xs text-slate-400">
                    <span className="w-2 h-2 rounded-full" style={{ background: PIE_COLORS[i] }} />
                    {d.name} ({d.value})
                  </div>
                ))}
              </div>
            </div>
            <div className="card flex flex-col justify-center gap-5">
              <WinRateBar winRate={stats.winRate} />
              <div>
                <p className="text-xs text-slate-400 mb-1">Realized / Unrealized</p>
                <div className="h-2 bg-surface-700 rounded-full overflow-hidden flex">
                  {stats.realizedPnl !== 0 && (
                    <div
                      className="h-full bg-brand-500"
                      style={{
                        width: `${Math.abs(stats.realizedPnl) / (Math.abs(stats.realizedPnl) + Math.abs(stats.unrealizedPnl) + 0.01) * 100}%`
                      }}
                    />
                  )}
                  <div className="h-full bg-amber-500/60 flex-1" />
                </div>
                <div className="flex gap-3 mt-1 text-[10px] text-slate-500">
                  <span className="flex items-center gap-1"><span className="w-2 h-2 rounded-sm bg-brand-500" />Realized</span>
                  <span className="flex items-center gap-1"><span className="w-2 h-2 rounded-sm bg-amber-500/60" />Unrealized</span>
                </div>
              </div>
            </div>
          </div>

          {/* Open positions table */}
          {positions.length > 0 && (
            <div className="card overflow-hidden p-0">
              <div className="px-5 py-3 border-b border-slate-700">
                <p className="text-xs font-medium text-slate-400">Open Positions</p>
              </div>
              <div className="overflow-x-auto">
                <table className="w-full text-sm">
                  <thead>
                    <tr className="border-b border-slate-700/60">
                      {['Entry Price', 'Close Price', 'Amount', 'P&L', 'Status'].map(h => (
                        <th key={h} className="text-left text-xs font-medium text-slate-500 px-4 py-3">{h}</th>
                      ))}
                    </tr>
                  </thead>
                  <tbody>
                    {positions.map((pos, i) => (
                      <tr
                        key={pos.id}
                        className={clsx('border-b border-slate-700/40 last:border-0 hover:bg-surface-700/30', i % 2 !== 0 && 'bg-surface-700/10')}
                      >
                        <td className="px-4 py-3 font-mono text-slate-200">
                          ${pos.openPrice.toLocaleString(undefined, { minimumFractionDigits: 2 })}
                        </td>
                        <td className="px-4 py-3 font-mono text-slate-400">
                          {pos.closePrice != null ? `$${pos.closePrice.toLocaleString(undefined, { minimumFractionDigits: 2 })}` : '—'}
                        </td>
                        <td className="px-4 py-3 font-mono text-slate-200">{pos.amount.toFixed(6)}</td>
                        <td className="px-4 py-3"><PnlCell value={pos.profitLoss} /></td>
                        <td className="px-4 py-3 text-xs">
                          <span className={pos.status === 'Open' ? 'text-emerald-400' : 'text-slate-500'}>{pos.status}</span>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          )}
        </>
      ) : null}
    </div>
  )
}
