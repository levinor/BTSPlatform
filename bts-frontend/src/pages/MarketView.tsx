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
import type { MarketDataDto, SignalDto } from '../types/api'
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

function fmt(ts: string) {
  return new Date(ts).toLocaleDateString(undefined, { month: 'short', day: 'numeric', hour: '2-digit', minute: '2-digit' })
}

function fmtPrice(v: number) {
  return `$${v.toLocaleString(undefined, { minimumFractionDigits: 0, maximumFractionDigits: 0 })}`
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
  const [market, setMarket] = useState<MarketDataDto[]>([])
  const [signals, setSignals] = useState<SignalDto[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)
  const [limit, setLimit] = useState(100)

  useEffect(() => {
    if (!id) return
    setLoading(true)
    setError(null)
    Promise.all([api.market(id, limit), api.signals(id, 50)])
      .then(([m, s]) => {
        setMarket([...m].reverse())
        setSignals([...s].reverse())
      })
      .catch(ex => setError(ex instanceof Error ? ex.message : 'Failed to load'))
      .finally(() => setLoading(false))
  }, [id, limit])

  const chartData: ChartPoint[] = market.map(m => ({
    time: fmt(m.timestamp),
    open: m.open,
    high: m.high,
    low: m.low,
    close: m.close,
    volume: m.volume,
  }))

  const latestPrice = market.length > 0 ? market[market.length - 1].close : null
  const priceChange = market.length > 1
    ? market[market.length - 1].close - market[market.length - 2].close
    : null

  const priceUp = priceChange != null && priceChange >= 0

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
            <p className="text-xs text-slate-400 mb-0.5">Data points</p>
            <p className="text-lg font-mono text-white">{market.length}</p>
          </div>
        </div>
      )}

      {loading ? (
        <LoadingPane />
      ) : error ? (
        <ErrorPane message={error} />
      ) : (
        <>
          {/* Price chart */}
          <div className="card mb-6">
            <p className="text-xs font-medium text-slate-400 mb-4">Price (OHLC Close)</p>
            <ResponsiveContainer width="100%" height={300}>
              <ComposedChart data={chartData} margin={{ top: 4, right: 8, left: 0, bottom: 4 }}>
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
            <p className="text-xs font-medium text-slate-400 mb-4">Volume</p>
            <ResponsiveContainer width="100%" height={120}>
              <ComposedChart data={chartData} margin={{ top: 4, right: 8, left: 0, bottom: 4 }}>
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
