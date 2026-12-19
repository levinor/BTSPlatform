import { useState, useEffect } from 'react'
import { useNavigate } from 'react-router-dom'
import { api } from '../api/client'
import type { SimulationDto, SimulationStartRequest } from '../types/api'
import { PageHeader } from '../components/PageHeader'
import { LoadingPane, ErrorPane } from '../components/Feedback'
import clsx from 'clsx'

const STATUS_COLOR: Record<string, string> = {
  Running:   'text-emerald-400 bg-emerald-500/10 border-emerald-500/20',
  Pending:   'text-amber-400   bg-amber-500/10   border-amber-500/20',
  Completed: 'text-brand-400   bg-brand-500/10   border-brand-500/20',
  Failed:    'text-rose-400    bg-rose-500/10    border-rose-500/20',
  Paused:    'text-sky-300     bg-sky-500/10     border-sky-500/20',
}

function SimCard({
  sim,
  onClick,
  actions,
}: {
  sim: SimulationDto
  onClick: () => void
  actions?: React.ReactNode
}) {
  return (
    <button
      onClick={onClick}
      className="card w-full text-left hover:border-brand-500/40 hover:bg-surface-700/50 transition-all group"
    >
      <div className="flex items-start justify-between gap-3 mb-3">
        <div>
          <p className="font-semibold text-white group-hover:text-brand-400 transition-colors">
            {sim.symbol}
          </p>
          <p className="text-xs text-slate-500 font-mono mt-0.5">{sim.id.slice(0, 8)}…</p>
        </div>
        <span className={clsx('text-[10px] font-medium px-2 py-0.5 rounded-full border', STATUS_COLOR[sim.status])}>
          {sim.status}
        </span>
      </div>
      {actions && <div className="mb-4 flex flex-wrap justify-end gap-2">{actions}</div>}
      <div className="grid grid-cols-2 gap-3 text-xs">
        <div>
          <p className="text-slate-500">Capital</p>
          <p className="text-slate-200 font-mono">${sim.initialCapital.toLocaleString()}</p>
        </div>
        <div>
          <p className="text-slate-500">Exchange</p>
          <p className="text-slate-200">{sim.preferredExchange ?? '—'}</p>
        </div>
        <div className="col-span-2">
          <p className="text-slate-500">Created</p>
          <p className="text-slate-200">{new Date(sim.createdUtc).toLocaleString()}</p>
        </div>
      </div>
    </button>
  )
}

function NewSimModal({ onClose, onCreated }: { onClose: () => void; onCreated: (id: string) => void }) {
  const [form, setForm] = useState<SimulationStartRequest>({ symbol: 'BTCUSDT', initialCapital: 10000 })
  const [busy, setBusy] = useState(false)
  const [err, setErr] = useState<string | null>(null)

  async function submit(e: React.FormEvent) {
    e.preventDefault()
    setBusy(true)
    setErr(null)
    try {
      const sim = await api.simulations.start(form)
      onCreated(sim.id)
    } catch (ex: unknown) {
      setErr(ex instanceof Error ? ex.message : 'Unknown error')
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/60 backdrop-blur-sm">
      <div className="bg-surface-800 border border-slate-700 rounded-2xl w-full max-w-sm p-6 shadow-2xl">
        <h2 className="text-base font-semibold text-white mb-4">New Simulation</h2>
        <form onSubmit={submit} className="flex flex-col gap-4">
          <div>
            <div className="flex items-center justify-between mb-1">
              <label className="block text-xs text-slate-400">Symbol</label>
              <button
                type="button"
                onClick={() => setForm(f => ({ ...f, symbol: 'BTCUSDT' }))}
                className="text-[10px] font-medium uppercase tracking-wide text-brand-300 hover:text-brand-200"
              >
                Use BTC Default
              </button>
            </div>
            <input
              className="w-full bg-surface-900 border border-slate-700 rounded-lg px-3 py-2 text-sm text-white font-mono focus:outline-none focus:border-brand-500"
              value={form.symbol}
              onChange={e => setForm(f => ({ ...f, symbol: e.target.value }))}
              placeholder="BTCUSDT"
              required
            />
            <p className="mt-1 text-[11px] text-slate-500">BTC-first setup by default. Other symbols remain available once their market mapping is configured.</p>
          </div>
          <div>
            <label className="block text-xs text-slate-400 mb-1">Initial Capital (USD)</label>
            <input
              type="number"
              className="w-full bg-surface-900 border border-slate-700 rounded-lg px-3 py-2 text-sm text-white font-mono focus:outline-none focus:border-brand-500"
              value={form.initialCapital}
              onChange={e => setForm(f => ({ ...f, initialCapital: +e.target.value }))}
              min={1}
              required
            />
          </div>
          <div>
            <label className="block text-xs text-slate-400 mb-1">Exchange (optional)</label>
            <input
              className="w-full bg-surface-900 border border-slate-700 rounded-lg px-3 py-2 text-sm text-white focus:outline-none focus:border-brand-500"
              value={form.preferredExchange ?? ''}
              onChange={e => setForm(f => ({ ...f, preferredExchange: e.target.value || undefined }))}
              placeholder="Binance, Coinbase…"
            />
          </div>
          {err && <p className="text-xs text-rose-400">{err}</p>}
          <div className="flex gap-2 mt-1">
            <button
              type="button"
              onClick={onClose}
              className="flex-1 py-2 rounded-lg border border-slate-600 text-sm text-slate-300 hover:bg-surface-700 transition"
            >
              Cancel
            </button>
            <button
              type="submit"
              disabled={busy}
              className="flex-1 py-2 rounded-lg bg-brand-500 hover:bg-brand-600 text-sm font-medium text-white transition disabled:opacity-50"
            >
              {busy ? 'Starting…' : 'Start'}
            </button>
          </div>
        </form>
      </div>
    </div>
  )
}

export function Dashboard() {
  const navigate = useNavigate()
  const [sims, setSims] = useState<SimulationDto[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)
  const [showModal, setShowModal] = useState(false)
  const [resumingId, setResumingId] = useState<string | null>(null)
  const [pausingId, setPausingId] = useState<string | null>(null)
  const [closingId, setClosingId] = useState<string | null>(null)

  async function load(isPolling = false) {
    if (!isPolling) {
      setLoading(true)
    }
    setError(null)
    try {
      const data = await api.simulations.list()
      setSims(data)
    } catch (ex: unknown) {
      setError(ex instanceof Error ? ex.message : 'Failed to load simulations')
    } finally {
      if (!isPolling) {
        setLoading(false)
      }
    }
  }

  useEffect(() => {
    void load()

    const intervalId = window.setInterval(() => {
      void load(true)
    }, 10000)

    return () => window.clearInterval(intervalId)
  }, [])

  async function pauseSimulation(id: string) {
    setPausingId(id)
    setError(null)

    try {
      await api.simulations.pause(id)
      await load(true)
    } catch (ex: unknown) {
      setError(ex instanceof Error ? ex.message : 'Failed to pause simulation')
    } finally {
      setPausingId(null)
    }
  }

  async function resumeSimulation(id: string) {
    setResumingId(id)
    setError(null)

    try {
      await api.simulations.resume(id)
      await load(true)
    } catch (ex: unknown) {
      setError(ex instanceof Error ? ex.message : 'Failed to resume simulation')
    } finally {
      setResumingId(null)
    }
  }

  async function closePositions(id: string) {
    setClosingId(id)
    setError(null)

    try {
      await api.simulations.closePositions(id)
      await load(true)
    } catch (ex: unknown) {
      setError(ex instanceof Error ? ex.message : 'Failed to close positions')
    } finally {
      setClosingId(null)
    }
  }

  const running  = sims.filter(s => s.status === 'Running').length
  const pending  = sims.filter(s => s.status === 'Pending').length
  const paused   = sims.filter(s => s.status === 'Paused').length
  const completed = sims.filter(s => s.status === 'Completed').length

  return (
    <div className="p-8">
      <PageHeader
        title="Dashboard"
        subtitle="Monitor BTC-first strategy runs with room for future assets"
        actions={
          <button
            onClick={() => setShowModal(true)}
            className="flex items-center gap-1.5 px-3.5 py-2 rounded-lg bg-brand-500 hover:bg-brand-600 text-sm font-medium text-white transition"
          >
            <svg className="w-4 h-4" fill="none" viewBox="0 0 24 24" stroke="currentColor" strokeWidth={2}>
              <path strokeLinecap="round" strokeLinejoin="round" d="M12 4v16m8-8H4" />
            </svg>
            New Simulation
          </button>
        }
      />

      {/* Summary row */}
      <div className="grid grid-cols-2 sm:grid-cols-3 xl:grid-cols-5 gap-4 mb-8">
        {[
          { label: 'Total',     value: sims.length, accent: 'blue'  as const },
          { label: 'Running',   value: running,     accent: 'green' as const },
          { label: 'Pending',   value: pending,     accent: 'amber' as const },
          { label: 'Paused',    value: paused,      accent: 'sky'   as const },
          { label: 'Completed', value: completed,   accent: 'blue'  as const },
        ].map(({ label, value, accent }) => (
          <div key={label} className={clsx('card relative overflow-hidden')}>
            <div className={clsx('absolute inset-x-0 top-0 h-px bg-gradient-to-r', {
              'from-brand-500/40 to-transparent':   accent === 'blue',
              'from-emerald-500/40 to-transparent': accent === 'green',
              'from-amber-500/40 to-transparent':   accent === 'amber',
              'from-sky-500/40 to-transparent':     accent === 'sky',
            })} />
            <p className="text-xs text-slate-400 mb-1">{label}</p>
            <p className="text-2xl font-semibold text-white font-mono">{value}</p>
          </div>
        ))}
      </div>

      {/* Simulation list */}
      {loading ? (
        <LoadingPane />
      ) : error ? (
        <ErrorPane message={error} />
      ) : sims.length === 0 ? (
        <div className="flex flex-col items-center justify-center py-24 gap-3">
          <p className="text-slate-500 text-sm">No simulations yet.</p>
          <button
            onClick={() => setShowModal(true)}
            className="text-brand-400 text-sm hover:underline"
          >
            Start your first simulation →
          </button>
        </div>
      ) : (
        <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-4">
          {sims.map(sim => (
            <div key={sim.id}>
              <SimCard
                sim={sim}
                onClick={() => navigate(`/simulation/${sim.id}`)}
                actions={
                  <>
                {sim.status === 'Paused' && (
                  <button
                    type="button"
                    onClick={e => {
                      e.stopPropagation()
                      void resumeSimulation(sim.id)
                    }}
                    disabled={resumingId === sim.id}
                    className="rounded-md border border-emerald-500/30 bg-emerald-500/10 px-2.5 py-1 text-[10px] font-medium text-emerald-200 transition hover:bg-emerald-500/20 disabled:cursor-not-allowed disabled:opacity-50"
                  >
                    {resumingId === sim.id ? 'Resuming…' : 'Resume'}
                  </button>
                )}
                {(sim.status === 'Running' || sim.status === 'Pending') && (
                  <button
                    type="button"
                    onClick={e => {
                      e.stopPropagation()
                      void pauseSimulation(sim.id)
                    }}
                    disabled={pausingId === sim.id}
                    className="rounded-md border border-sky-500/30 bg-sky-500/10 px-2.5 py-1 text-[10px] font-medium text-sky-200 transition hover:bg-sky-500/20 disabled:cursor-not-allowed disabled:opacity-50"
                  >
                    {pausingId === sim.id ? 'Pausing…' : 'Pause'}
                  </button>
                )}
                {(sim.status === 'Running' || sim.status === 'Pending' || sim.status === 'Paused') && (
                  <button
                    type="button"
                    onClick={e => {
                      e.stopPropagation()
                      void closePositions(sim.id)
                    }}
                    disabled={closingId === sim.id}
                    className="rounded-md border border-rose-500/30 bg-rose-500/10 px-2.5 py-1 text-[10px] font-medium text-rose-300 transition hover:bg-rose-500/20 disabled:cursor-not-allowed disabled:opacity-50"
                  >
                    {closingId === sim.id ? 'Closing…' : 'Close Positions'}
                  </button>
                )}
                  </>
                }
              />
            </div>
          ))}
        </div>
      )}

      {showModal && (
        <NewSimModal
          onClose={() => setShowModal(false)}
          onCreated={id => { setShowModal(false); load(); navigate(`/simulation/${id}`) }}
        />
      )}
    </div>
  )
}
