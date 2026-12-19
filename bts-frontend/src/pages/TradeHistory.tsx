import { useState, useEffect } from 'react'
import { useParams } from 'react-router-dom'
import { api } from '../api/client'
import type { TradeDto, TradeType } from '../types/api'
import { PageHeader } from '../components/PageHeader'
import { LoadingPane, ErrorPane } from '../components/Feedback'
import clsx from 'clsx'

function TypeBadge({ type }: { type: TradeType }) {
  return (
    <span className={clsx(
      'inline-flex items-center px-2.5 py-0.5 rounded-full text-xs font-medium border',
      type === 'Buy'
        ? 'bg-emerald-500/10 text-emerald-400 border-emerald-500/20'
        : 'bg-rose-500/10 text-rose-400 border-rose-500/20',
    )}>
      {type === 'Buy' ? '▲ Buy' : '▼ Sell'}
    </span>
  )
}

export function TradeHistory() {
  const { id } = useParams<{ id: string }>()
  const [trades, setTrades] = useState<TradeDto[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)
  const [limit, setLimit] = useState(200)
  const [filter, setFilter] = useState<'All' | 'Buy' | 'Sell'>('All')

  async function load(isPolling = false) {
    if (!id) return
    if (!isPolling) {
      setLoading(true)
    }
    setError(null)

    try {
      const data = await api.trades(id, limit)
      setTrades(data)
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
    }, 10000)

    return () => window.clearInterval(intervalId)
  }, [id, limit])

  const filtered = filter === 'All' ? trades : trades.filter(t => t.type === filter)
  const buys  = trades.filter(t => t.type === 'Buy').length
  const sells = trades.filter(t => t.type === 'Sell').length
  const totalVolume = trades.reduce((sum, t) => sum + t.amount * t.price, 0)

  return (
    <div className="p-8">
      <PageHeader
        title="Trade History"
        subtitle={`${trades.length} trades`}
        actions={
          <select
            className="bg-surface-800 border border-slate-700 rounded-lg px-3 py-1.5 text-xs text-slate-300 focus:outline-none focus:border-brand-500"
            value={limit}
            onChange={e => setLimit(+e.target.value)}
          >
            {[50, 100, 200, 500, 1000].map(n => (
              <option key={n} value={n}>Last {n}</option>
            ))}
          </select>
        }
      />

      {/* Summary cards */}
      <div className="grid grid-cols-2 sm:grid-cols-4 gap-4 mb-6">
        <div className="card">
          <p className="text-xs text-slate-400 mb-1">Total Trades</p>
          <p className="text-2xl font-mono font-semibold text-white">{trades.length}</p>
        </div>
        <div className="card">
          <p className="text-xs text-slate-400 mb-1">Buys</p>
          <p className="text-2xl font-mono font-semibold text-emerald-400">{buys}</p>
        </div>
        <div className="card">
          <p className="text-xs text-slate-400 mb-1">Sells</p>
          <p className="text-2xl font-mono font-semibold text-rose-400">{sells}</p>
        </div>
        <div className="card">
          <p className="text-xs text-slate-400 mb-1">Total Volume</p>
          <p className="text-2xl font-mono font-semibold text-white">
            ${totalVolume.toLocaleString(undefined, { maximumFractionDigits: 0 })}
          </p>
        </div>
      </div>

      {/* Filter tabs */}
      <div className="flex gap-1 mb-4">
        {(['All', 'Buy', 'Sell'] as const).map(f => (
          <button
            key={f}
            onClick={() => setFilter(f)}
            className={clsx(
              'px-3 py-1.5 rounded-lg text-xs font-medium transition',
              filter === f
                ? 'bg-brand-500/20 text-brand-400 border border-brand-500/30'
                : 'text-slate-400 hover:text-slate-200 hover:bg-surface-700',
            )}
          >
            {f}
          </button>
        ))}
        <span className="ml-auto text-xs text-slate-500 flex items-center">{filtered.length} shown</span>
      </div>

      {loading ? (
        <LoadingPane />
      ) : error ? (
        <ErrorPane message={error} />
      ) : filtered.length === 0 ? (
        <div className="flex items-center justify-center py-24">
          <p className="text-slate-500 text-sm">No trades found.</p>
        </div>
      ) : (
        <div className="card overflow-hidden p-0">
          <div className="overflow-x-auto">
            <table className="w-full text-sm">
              <thead>
                <tr className="border-b border-slate-700">
                  {['Time', 'Type', 'Amount', 'Price', 'Value', 'Status'].map(h => (
                    <th key={h} className="text-left text-xs font-medium text-slate-500 px-4 py-3">
                      {h}
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {filtered.map((trade, i) => (
                  <tr
                    key={trade.id}
                    className={clsx(
                      'border-b border-slate-700/40 last:border-0 transition-colors hover:bg-surface-700/30',
                      i % 2 === 0 ? '' : 'bg-surface-700/10',
                    )}
                  >
                    <td className="px-4 py-3 text-slate-400 text-xs whitespace-nowrap">
                      {new Date(trade.timestamp).toLocaleString()}
                    </td>
                    <td className="px-4 py-3">
                      <TypeBadge type={trade.type} />
                    </td>
                    <td className="px-4 py-3 font-mono text-slate-200">
                      {trade.amount.toFixed(6)}
                    </td>
                    <td className="px-4 py-3 font-mono text-slate-200">
                      ${trade.price.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
                    </td>
                    <td className="px-4 py-3 font-mono text-slate-200">
                      ${(trade.amount * trade.price).toLocaleString(undefined, { maximumFractionDigits: 2 })}
                    </td>
                    <td className="px-4 py-3">
                      <span className={clsx(
                        'text-xs',
                        trade.status === 'Open' ? 'text-amber-400' : 'text-slate-500',
                      )}>
                        {trade.status}
                      </span>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}
    </div>
  )
}
