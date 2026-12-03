import { createContext, useCallback, useContext, useEffect, useRef, useState, type ReactNode } from 'react'

export type User = { id: string; email: string; name: string; roles: string[] }
export type LoginResult = { done: true } | { done: false; mfaToken: string; setupRequired: boolean }
type AuthState = {
  user: User | null
  ready: boolean
  login: (email: string, password: string) => Promise<LoginResult>
  verifyMfa: (mfaToken: string, code: string) => Promise<string[]>
  logout: () => Promise<void>
}

const IDLE_MS = 15 * 60 * 1000           // HIPAA automatic logoff
let accessToken: string | null = null    // memory only
let refreshing: Promise<User | null> | null = null

export const getAccessToken = () => accessToken

async function post(path: string, body?: unknown) {
  const res = await fetch(`/api/auth/${path}`, {
    method: 'POST',
    credentials: 'include',
    headers: body ? { 'Content-Type': 'application/json' } : undefined,
    body: body ? JSON.stringify(body) : undefined,
  })
  if (!res.ok) {
    const problem = await res.json().catch(() => null)
    throw new Error(problem?.detail ?? (res.status === 429 ? 'Too many attempts. Wait a minute and try again.' : `Sign-in failed (${res.status})`))
  }
  return res.status === 204 ? null : res.json()
}

export function mfaSetup(mfaToken: string): Promise<{ sharedKey: string; authenticatorUri: string }> {
  return post('mfa/setup', { mfaToken })
}

export function refreshSession(): Promise<User | null> {
  refreshing ??= post('refresh')
    .then(d => { accessToken = d.accessToken; return d.user as User })
    .catch(() => { accessToken = null; return null })
    .finally(() => { refreshing = null })
  return refreshing
}

const AuthContext = createContext<AuthState | null>(null)

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<User | null>(null)
  const [ready, setReady] = useState(false)
  const timer = useRef<number | undefined>(undefined)

  useEffect(() => { refreshSession().then(u => { setUser(u); setReady(true) }) }, [])

  const login = useCallback(async (email: string, password: string): Promise<LoginResult> => {
    const d = await post('login', { email, password })
    if (d.mfaToken) return { done: false, mfaToken: d.mfaToken, setupRequired: d.mfaSetupRequired }
    accessToken = d.accessToken
    setUser(d.user)
    return { done: true }
  }, [])

  const verifyMfa = useCallback(async (mfaToken: string, code: string) => {
    const d = await post('mfa/verify', { mfaToken, code })
    accessToken = d.accessToken
    setUser(d.user)
    return (d.recoveryCodes ?? []) as string[]
  }, [])

  const logout = useCallback(async () => {
    try { await post('logout') } catch { /* signed out locally anyway */ }
    accessToken = null
    setUser(null)
  }, [])

  useEffect(() => {
    if (!user) return
    const reset = () => {
      window.clearTimeout(timer.current)
      timer.current = window.setTimeout(logout, IDLE_MS)
    }
    const events = ['mousemove', 'keydown', 'click', 'touchstart', 'scroll']
    events.forEach(e => window.addEventListener(e, reset, { passive: true }))
    reset()
    return () => {
      window.clearTimeout(timer.current)
      events.forEach(e => window.removeEventListener(e, reset))
    }
  }, [user, logout])

  return <AuthContext.Provider value={{ user, ready, login, verifyMfa, logout }}>{children}</AuthContext.Provider>
}

export function useAuth() {
  const ctx = useContext(AuthContext)
  if (!ctx) throw new Error('useAuth must be used inside AuthProvider')
  return ctx
}