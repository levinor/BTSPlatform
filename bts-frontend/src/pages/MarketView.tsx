import { useState, useEffect } from 'react'
import { useParams } from 'react-router-dom'
import {
  ResponsiveContainer,
  ComposedChart,
  XAxis,
  YAxis,
  CartesianGrid,
  Tooltip,
  Bar,
  Line,
  Legend,
} from 'recharts'
import { api } from '../api/client'
import type { MarketDataDto, SignalDto, SimulationDto } from '../types/api'
import { PageHeader } from '../components/PageHeader'
import { LoadingPane, ErrorPane } from '../components/Feedback'
import { SignalBadge } from '../components/DataDisplay'

type ChartPoint = {
  time: string
  close: number
  open: number
  high: number
  low: number
  volume: number
}

type ViewMode = 'Live' | 'Historical'

function fmt(ts: string) {
  return new Date(ts).toLocaleDateString(undefined, { month: 'short', day: 'numeric', hour: '2-digit', minute: '2-digit' })
}

function fmtPrice(v: number) {
  return `$${v.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`
}

function extractMlPrediction(reason: string): 'BUY' | 'SELL' | 'HOLD' | 'UNKNOWN' {
  const match = reason.match(/ML prediction suggests\s+(BUY|SELL|HOLD)/i)
  if (!match) return 'UNKNOWN'
  return match[1].toUpperCase() as 'BUY' | 'SELL' | 'HOLD'
}

function extractScore(reason: string): number | null {
  const match = reason.match(/Score=\s*(-?\d+)/i)
  if (!match) return null
  const parsed = Number(match[1])
  return Number.isFinite(parsed) ? parsed : null
}

// Custom OHLC candlestick using ComposedChart
function CandleTooltip({ active, payload, label }: { active?: boolean; payload?: { value: number; name: string }[]; label?: string }) {
  if (!active || !payload?.length) return null
  const map = Object.fromEntries(payload.map(p => [p.name, p.value]))
  return (
    <div className="bg-surface-800 border border-slate-700 rounded-lg p-3 text-xs space-y-1">
      <p className="text-slate-400 mb-1.5">{label}</p>
      {[['Open', map['open']], ['High', map['high']], ['Low', map['low']], ['Close', map['close']]].map(([k, v]) => (
        <div key={String(k)} className="flex justify-between gap-6">
          <span className="text-slate-400">{k}</span>
          <span className="text-white font-mono">{typeof v === 'number' ? fmtPrice(v) : '—'}</span>
        </div>
      ))}
    </div>
  )
}

export function MarketView() {
  const { id } = useParams<{ id: string }>()
  const [simulation, setSimulation] = useState<SimulationDto | null>(null)
  const [market, setMarket] = useState<MarketDataDto[]>([])
  const [signals, setSignals] = useState<SignalDto[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)
  const [limit, setLimit] = useState(100)
  const [mode, setMode] = useState<ViewMode>('Live')

  async function load(isPolling = false) {
    if (!id) return
    if (!isPolling) {
      setLoading(true)
    }
    setError(null)

    try {
      const [sim, m, s] = await Promise.all([api.simulations.get(id), api.market(id, limit), api.signals(id, 50)])
      setSimulation(sim)
      setMarket([...m].reverse())
      setSignals([...s].reverse())
    } catch (ex: unknown) {
      setError(ex instanceof Error ? ex.message : 'Failed to load')
    } finally {
      if (!isPolling) {
        setLoading(false)
      }
    }
  }

  useEffect(() => {
    if (!id) return
    void load()

    const intervalId = window.setInterval(() => {
      void load(true)
    }, market.length === 0 ? 2000 : 5000)

    return () => window.clearInterval(intervalId)
  }, [id, limit, market.length])

  const simulationStartedUtc = simulation?.startedUtc ?? null

  const liveMarket = simulationStartedUtc
    ? market.filter(point => new Date(point.timestamp).getTime() >= new Date(simulationStartedUtc).getTime())
    : market

  const visibleMarket = liveMarket.length >= 2 ? liveMarket : market

  const chartData: ChartPoint[] = visibleMarket.map(m => ({
    time: fmt(m.timestamp),
    open: m.open,
    high: m.high,
    low: m.low,
    close: m.close,
    volume: m.volume,
  }))

  const historicalChartData: ChartPoint[] = market.map(m => ({
    time: fmt(m.timestamp),
    open: m.open,
    high: m.high,
    low: m.low,
    close: m.close,
    volume: m.volume,
  }))

  const latestPrice = visibleMarket.length > 0 ? visibleMarket[visibleMarket.length - 1].close : null
  const priceChange = visibleMarket.length > 1
    ? visibleMarket[visibleMarket.length - 1].close - visibleMarket[visibleMarket.length - 2].close
    : null

  const priceUp = priceChange != null && priceChange >= 0
  const latestSignal = signals.length > 0 ? signals[signals.length - 1] : null
  const latestMlPrediction = latestSignal ? extractMlPrediction(latestSignal.reason) : 'UNKNOWN'
  const latestScore = latestSignal ? extractScore(latestSignal.reason) : null

  const activeData = mode === 'Live' ? chartData : historicalChartData
  const activeDataLabel = mode === 'Live' ? 'live window' : 'full historical window'

  return (
    <div className="p-8">
      <PageHeader
        title="Market View"
        subtitle={id ? `Simulation ${id.slice(0, 8)}…` : ''}
        actions={
          <select
            className="bg-surface-800 border border-slate-700 rounded-lg px-3 py-1.5 text-xs text-slate-300 focus:outline-none focus:border-brand-500"
            value={limit}
            onChange={e => setLimit(+e.target.value)}
          >
            {[50, 100, 200, 500].map(n => (
              <option key={n} value={n}>Last {n}</option>
            ))}
          </select>
        }
      />

      {/* Price header */}
      {latestPrice != null && (
        <div className="card mb-6 flex items-center gap-6">
          <div>
            <p className="text-xs text-slate-400 mb-0.5">Latest Close</p>
            <p className="text-3xl font-mono font-semibold text-white">{fmtPrice(latestPrice)}</p>
          </div>
          {priceChange != null && (
            <div>
              <p className="text-xs text-slate-400 mb-0.5">Change</p>
              <p className={`text-lg font-mono font-medium ${priceUp ? 'text-emerald-400' : 'text-rose-400'}`}>
                {priceUp ? '+' : ''}{fmtPrice(priceChange)}
              </p>
            </div>
          )}
          <div className="ml-auto text-right">
            <p className="text-xs text-slate-400 mb-0.5">Visible points</p>
            <p className="text-lg font-mono text-white">{visibleMarket.length}</p>
          </div>
        </div>
      )}

      {/* Live strategy status */}
      <div className="grid grid-cols-1 md:grid-cols-4 gap-4 mb-6">
        <div className="card">
          <p className="text-xs text-slate-400 mb-1">Last price</p>
          <p className="text-xl font-mono text-white">{latestPrice != null ? fmtPrice(latestPrice) : '—'}</p>
        </div>
        <div className="card">
          <p className="text-xs text-slate-400 mb-1">Last ML prediction</p>
          <p className="text-xl font-mono text-white">{latestMlPrediction}</p>
        </div>
        <div className="card">
          <p className="text-xs text-slate-400 mb-1">Last signal</p>
          <div className="mt-0.5">{latestSignal ? <SignalBadge type={latestSignal.signalType} /> : <span className="text-slate-500 text-sm">—</span>}</div>
        </div>
        <div className="card">
          <p className="text-xs text-slate-400 mb-1">Score</p>
          <p className="text-xl font-mono text-white">{latestScore != null ? latestScore : '—'}</p>
          {latestSignal && (
            <p className="text-[11px] text-slate-500 mt-1">{new Date(latestSignal.timestamp).toLocaleTimeString()}</p>
          )}
        </div>
      </div>

      {loading ? (
        <LoadingPane />
      ) : error ? (
        <ErrorPane message={error} />
      ) : market.length === 0 ? (
        <div className="card flex flex-col items-center justify-center py-20 gap-2">
          <p className="text-sm text-slate-300">Waiting for the first market snapshot…</p>
          <p className="text-xs text-slate-500">This view refreshes automatically every few seconds while the strategy is starting.</p>
        </div>
      ) : (
        <>
          <div className="mb-4 flex items-center gap-2">
            {(['Live', 'Historical'] as const).map(item => (
              <button
                key={item}
                type="button"
                onClick={() => setMode(item)}
                className={`px-3 py-1.5 rounded-lg text-xs border transition ${mode === item
                  ? 'border-sky-500 text-sky-300 bg-sky-500/10'
                  : 'border-slate-700 text-slate-400 hover:text-slate-200 hover:border-slate-500'}`}
              >
                {item}
              </button>
            ))}
          </div>

          {/* Price chart */}
          <div className="card mb-6">
            <div className="flex items-center justify-between gap-3 mb-4">
              <p className="text-xs font-medium text-slate-400">Price ({activeDataLabel})</p>
              {simulationStartedUtc && (
                <p className="text-[11px] text-slate-500">
                  Showing data since {new Date(simulationStartedUtc).toLocaleTimeString()}
                </p>
              )}
            </div>
            <ResponsiveContainer width="100%" height={300}>
              <ComposedChart data={activeData} margin={{ top: 4, right: 8, left: 0, bottom: 4 }}>
                <CartesianGrid strokeDasharray="3 3" stroke="#334155" vertical={false} />
                <XAxis
                  dataKey="time"
                  tick={{ fill: '#64748b', fontSize: 10 }}
                  tickLine={false}
                  axisLine={false}
                  interval="preserveStartEnd"
                />
                <YAxis
                  tick={{ fill: '#64748b', fontSize: 10 }}
                  tickLine={false}
                  axisLine={false}
                  tickFormatter={fmtPrice}
                  width={72}
                  domain={['auto', 'auto']}
                />
                <Tooltip content={<CandleTooltip />} />
                <Line type="monotone" dataKey="close" name="close" stroke="#0ea5e9" strokeWidth={2} dot={false} />
                <Line type="monotone" dataKey="high"  name="high"  stroke="#10b981" strokeWidth={1} dot={false} strokeDasharray="3 2" />
                <Line type="monotone" dataKey="low"   name="low"   stroke="#f43f5e" strokeWidth={1} dot={false} strokeDasharray="3 2" />
                <Legend
                  wrapperStyle={{ fontSize: 11, paddingTop: 8 }}
                  formatter={v => <span style={{ color: '#94a3b8' }}>{v}</span>}
                />
              </ComposedChart>
            </ResponsiveContainer>
          </div>

          {/* Volume chart */}
          <div className="card mb-6">
            <p className="text-xs font-medium text-slate-400 mb-4">Volume ({activeDataLabel})</p>
            <ResponsiveContainer width="100%" height={120}>
              <ComposedChart data={activeData} margin={{ top: 4, right: 8, left: 0, bottom: 4 }}>
                <CartesianGrid strokeDasharray="3 3" stroke="#334155" vertical={false} />
                <XAxis dataKey="time" hide />
                <YAxis tick={{ fill: '#64748b', fontSize: 10 }} tickLine={false} axisLine={false} width={72} />
                <Tooltip
                  contentStyle={{ backgroundColor: '#1e293b', border: '1px solid #334155', borderRadius: 8, fontSize: 11 }}
                  labelStyle={{ color: '#64748b' }}
                  itemStyle={{ color: '#cbd5e1' }}
                />
                <Bar dataKey="volume" fill="#0ea5e920" stroke="#0ea5e9" strokeWidth={1} radius={[2, 2, 0, 0]} />
              </ComposedChart>
            </ResponsiveContainer>
          </div>

          <div className="card mb-6">
            <p className="text-xs font-medium text-slate-400 mb-4">Historical price context</p>
            <ResponsiveContainer width="100%" height={220}>
              <ComposedChart data={historicalChartData} margin={{ top: 4, right: 8, left: 0, bottom: 4 }}>
                <CartesianGrid strokeDasharray="3 3" stroke="#334155" vertical={false} />
                <XAxis dataKey="time" tick={{ fill: '#64748b', fontSize: 10 }} tickLine={false} axisLine={false} interval="preserveStartEnd" />
                <YAxis tick={{ fill: '#64748b', fontSize: 10 }} tickLine={false} axisLine={false} tickFormatter={fmtPrice} width={72} domain={['auto', 'auto']} />
                <Tooltip content={<CandleTooltip />} />
                <Line type="monotone" dataKey="close" name="close" stroke="#f59e0b" strokeWidth={2} dot={false} />
              </ComposedChart>
            </ResponsiveContainer>
          </div>

          {/* Recent signals */}
          {signals.length > 0 && (
            <div className="card">
              <p className="text-xs font-medium text-slate-400 mb-4">Recent Signals</p>
              <div className="flex flex-col gap-2">
                {signals.slice(-10).reverse().map(sig => (
                  <div key={sig.id} className="flex items-start gap-3 py-2 border-b border-slate-700/40 last:border-0">
                    <SignalBadge type={sig.signalType} />
                    <div className="flex-1 min-w-0">
                      <p className="text-xs text-slate-300 truncate">{sig.reason}</p>
                    </div>
                    <p className="text-[10px] text-slate-500 whitespace-nowrap">{new Date(sig.timestamp).toLocaleTimeString()}</p>
                  </div>
                ))}
              </div>
            </div>
          )}
        </>
      )}
    </div>
  )
}
