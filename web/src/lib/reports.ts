import { apiBlob } from './api'

export type Preset = '7d' | '30d' | '90d' | 'month' | 'custom'
export const PRESETS: { id: Preset; label: string }[] = [
  { id: '7d', label: 'Last 7 days' },
  { id: '30d', label: 'Last 30 days' },
  { id: '90d', label: 'Last 90 days' },
  { id: 'month', label: 'This month' },
  { id: 'custom', label: 'Custom dates' },
]

const pad = (n: number) => String(n).padStart(2, '0')

/** yyyy-MM-dd in the browser's own time zone (toISOString would shift the day for anyone east of UTC). */
export const isoDay = (d: Date) => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`

export function presetRange(p: Exclude<Preset, 'custom'>, today = new Date()): { from: string; to: string } {
  const to = isoDay(today)
  if (p === 'month') return { from: isoDay(new Date(today.getFullYear(), today.getMonth(), 1)), to }
  const days = p === '7d' ? 7 : p === '30d' ? 30 : 90
  return { from: isoDay(new Date(today.getFullYear(), today.getMonth(), today.getDate() - (days - 1))), to }
}

export type ReportFilters = { from: string; to: string; payerId: string }

/** The query string every report endpoint understands. */
export function filterQuery(f: ReportFilters, extra: Record<string, string> = {}) {
  const qs = new URLSearchParams({ from: f.from, to: f.to, ...extra })
  if (f.payerId) qs.set('payerId', f.payerId)
  return qs.toString()
}

/** Why the dates can't be used, or null when they are fine. Mirrors the server's checks. */
export function rangeProblem(from: string, to: string): string | null {
  if (!from || !to) return 'Pick both dates.'
  const days = (Date.parse(to) - Date.parse(from)) / 86_400_000
  if (Number.isNaN(days)) return 'Pick both dates.'
  if (days < 0) return 'The end date is before the start date.'
  if (days > 366) return 'Pick a range of one year or less.'
  return null
}

/** Fetches the file with the sign-in token (a plain link can't carry it), then saves it. */
export async function downloadReport(format: 'pdf' | 'xlsx', f: ReportFilters) {
  const blob = await apiBlob(`/api/claims/reports/export?${filterQuery(f, { format })}`)
  const url = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = url
  a.download = `claimsdesk-report-${f.from}-to-${f.to}.${format}`
  document.body.appendChild(a)
  a.click()
  a.remove()
  setTimeout(() => URL.revokeObjectURL(url), 10_000)
}
