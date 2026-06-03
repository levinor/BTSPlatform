import { useState, useEffect } from 'react'
import { useParams } from 'react-router-dom'
import {
  ResponsiveContainer,
  Tooltip,
  PieChart,
  Pie,
  Cell,
} from 'recharts'
import { api } from '../api/client'
import type { PortfolioStatsDto, PositionDto } from '../types/api'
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

export function Portfolio() {
  const { id } = useParams<{ id: string }>()
  const [stats, setStats] = useState<PortfolioStatsDto | null>(null)
  const [positions, setPositions] = useState<PositionDto[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)
  const [priceInput, setPriceInput] = useState('')
  const [refreshing, setRefreshing] = useState(false)

  async function loadStats(price?: number) {
    if (!id) return
    setRefreshing(true)
    try {
      const [s, p] = await Promise.all([
        api.portfolio(id, price),
        api.positions(id),
      ])
      setStats(s)
      setPositions(p)
    } catch (ex: unknown) {
      setError(ex instanceof Error ? ex.message : 'Failed to load')
    } finally {
      setRefreshing(false)
    }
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
          <div className="flex items-center gap-2">
            <input
              className="bg-surface-800 border border-slate-700 rounded-lg px-3 py-1.5 text-xs text-white font-mono w-36 focus:outline-none focus:border-brand-500"
              placeholder="Current price…"
              value={priceInput}
              onChange={e => setPriceInput(e.target.value)}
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
      ) : error ? (
        <ErrorPane message={error} />
      ) : stats ? (
        <>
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
