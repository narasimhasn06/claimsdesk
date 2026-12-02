import { getAccessToken, refreshSession } from './auth'

export async function api<T>(path: string, init: RequestInit = {}): Promise<T> {
  const send = () => {
    const headers = new Headers(init.headers)
    const token = getAccessToken()
    if (token) headers.set('Authorization', `Bearer ${token}`)
    return fetch(path, { ...init, headers, credentials: 'include' })
  }
  let res = await send()
  if (res.status === 401 && (await refreshSession())) res = await send()   // token expired: refresh once, retry
  if (!res.ok) throw new Error(`Request failed (${res.status})`)
  return res.json() as Promise<T>
}