import { Routes, Route, Navigate } from 'react-router-dom'
import { Layout } from './components/Layout'
import { Dashboard } from './pages/Dashboard'
import { MarketView } from './pages/MarketView'
import { TradeHistory } from './pages/TradeHistory'
import { Portfolio } from './pages/Portfolio'

export default function App() {
  return (
    <Routes>
      <Route element={<Layout />}>
        {/* Dashboard — simulation picker */}
        <Route index element={<Dashboard />} />

        {/* Simulation sub-pages */}
        <Route path="simulation/:id">
          <Route index element={<Navigate to="market" replace />} />
          <Route path="market"    element={<MarketView />} />
          <Route path="trades"    element={<TradeHistory />} />
          <Route path="portfolio" element={<Portfolio />} />
        </Route>
      </Route>

      {/* Fallback */}
      <Route path="*" element={<Navigate to="/" replace />} />
    </Routes>
  )
}
