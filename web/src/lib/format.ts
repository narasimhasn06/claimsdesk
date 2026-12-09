import type { ClaimStatus, DocStatus } from './types'

const money = new Intl.NumberFormat('en-US', { style: 'currency', currency: 'USD' })
export const formatMoney = (n: number | null | undefined) => (n == null ? '—' : money.format(n))

export const formatDate = (iso: string | null | undefined) =>
  iso ? new Date(iso.length === 10 ? `${iso}T00:00:00` : iso).toLocaleDateString('en-US', { year: 'numeric', month: 'short', day: 'numeric' }) : '—'

export const formatDateTime = (iso: string) =>
  new Date(iso.endsWith('Z') || iso.includes('+') ? iso : `${iso}Z`).toLocaleString('en-US', { dateStyle: 'medium', timeStyle: 'short' })

export const CLAIM_STATUSES: ClaimStatus[] = ['Submitted', 'InReview', 'Paid', 'PartiallyPaid', 'Denied']

const claimLabels: Record<ClaimStatus, string> = {
  Submitted: 'Submitted', InReview: 'In review', Paid: 'Paid', PartiallyPaid: 'Partly paid', Denied: 'Denied',
}
const docLabels: Record<DocStatus, string> = { Processing: 'Reading…', NeedsReview: 'Needs review', Imported: 'Imported' }

export const statusLabel = (s: string) => claimLabels[s as ClaimStatus] ?? docLabels[s as DocStatus] ?? s

export type Tone = 'ok' | 'warn' | 'bad' | 'info' | 'neutral'
export const statusTone = (s: string): Tone =>
  ({ Paid: 'ok', Imported: 'ok', PartiallyPaid: 'warn', NeedsReview: 'warn', InReview: 'info', Processing: 'info', Denied: 'bad' } as Record<string, Tone>)[s] ?? 'neutral'
/** For amounts that carry their own currency, like a Razorpay payment (USD or INR in test mode). */
export const formatMoneyIn = (n: number, currency: string) =>
  new Intl.NumberFormat('en-US', { style: 'currency', currency }).format(n)
