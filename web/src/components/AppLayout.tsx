import { Navigate, NavLink, Outlet } from 'react-router'
import { useAuth } from '../lib/auth'
import { useTheme, type Theme } from '../lib/theme'

const nav = [
  { to: '/', label: 'Dashboard' },
  { to: '/claims', label: 'Claims' },
  { to: '/review', label: 'Review' },
  { to: '/settings', label: 'Settings' },
]

export default function AppLayout() {
  const { user, ready, logout } = useAuth()
  const { theme, setTheme } = useTheme()
  if (!ready) return <p className="p-8 text-slate-500">Loading…</p>
  if (!user) return <Navigate to="/login" replace />

  const side = ({ isActive }: { isActive: boolean }) =>
    `rounded-lg px-3 py-2 text-sm font-medium ${isActive ? 'bg-brand-600 text-white' : 'text-slate-600 hover:bg-slate-100 dark:text-slate-300 dark:hover:bg-slate-800'}`
  const bottom = ({ isActive }: { isActive: boolean }) =>
    `py-3 text-center text-xs ${isActive ? 'font-semibold text-brand-600 dark:text-teal-400' : 'text-slate-500'}`

  return (
    <div className="min-h-dvh bg-slate-50 text-slate-900 md:grid md:grid-cols-[14rem_1fr] dark:bg-slate-950 dark:text-slate-100">
      <aside className="hidden border-r border-slate-200 p-4 md:flex md:flex-col md:gap-1 dark:border-slate-800">
        <p className="mb-4 px-3 text-lg font-semibold">ClaimsDesk</p>
        {nav.map(n => <NavLink key={n.to} to={n.to} end className={side}>{n.label}</NavLink>)}
      </aside>
      <div className="flex min-h-dvh flex-col pb-14 md:pb-0">
        <header className="flex items-center justify-between gap-3 border-b border-slate-200 px-4 py-3 dark:border-slate-800">
          <span className="text-sm text-slate-500">Fake demo data</span>
          <div className="flex items-center gap-2">
            <select aria-label="Theme" value={theme} onChange={e => setTheme(e.target.value as Theme)}
              className="rounded-lg border border-slate-300 bg-white px-2 py-1 text-sm dark:border-slate-700 dark:bg-slate-900">
              <option value="system">System</option>
              <option value="light">Light</option>
              <option value="dark">Dark</option>
            </select>
            <span className="hidden text-sm sm:inline">{user.name} · {user.roles.join(', ')}</span>
            <button onClick={logout} className="rounded-lg px-2 py-1 text-sm hover:bg-slate-100 dark:hover:bg-slate-800">Sign out</button>
          </div>
        </header>
        <main className="flex-1 p-4 md:p-6"><Outlet /></main>
      </div>
      <nav className="fixed inset-x-0 bottom-0 grid grid-cols-4 border-t border-slate-200 bg-white md:hidden dark:border-slate-800 dark:bg-slate-900">
        {nav.map(n => <NavLink key={n.to} to={n.to} end className={bottom}>{n.label}</NavLink>)}
      </nav>
    </div>
  )
}