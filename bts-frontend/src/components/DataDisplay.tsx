import clsx from 'clsx'
import type { SignalType } from '../types/api'

export function SignalBadge({ type }: { type: SignalType }) {
  return (
    <span className={clsx(
      type === 'Buy'  && 'badge-buy',
      type === 'Sell' && 'badge-sell',
      type === 'Hold' && 'badge-hold',
    )}>
      {type.toUpperCase()}
    </span>
  )
}

export function PnlCell({ value }: { value: number }) {
  const cls = value > 0 ? 'stat-positive' : value < 0 ? 'stat-negative' : 'stat-neutral'
  const sign = value > 0 ? '+' : ''
  return <span className={cls}>{sign}{value.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}</span>
}

export function StatCard({
  label,
  value,
  sub,
  accent,
}: {
  label: string
  value: React.ReactNode
  sub?: React.ReactNode
  accent?: 'green' | 'red' | 'blue' | 'amber'
}) {
  const accentLine = {
    green: 'from-emerald-500/40 to-transparent',
    red:   'from-rose-500/40   to-transparent',
    blue:  'from-brand-500/40  to-transparent',
    amber: 'from-amber-500/40  to-transparent',
  }[accent ?? 'blue']

  return (
    <div className="card relative overflow-hidden">
      <div className={clsx('absolute inset-x-0 top-0 h-px bg-gradient-to-r', accentLine)} />
      <p className="text-xs text-slate-400 mb-1.5">{label}</p>
      <div className="text-2xl font-semibold text-white font-mono">{value}</div>
      {sub && <p className="mt-1 text-xs text-slate-500">{sub}</p>}
    </div>
  )
}
