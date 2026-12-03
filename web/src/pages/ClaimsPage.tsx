import { useQuery, keepPreviousData } from '@tanstack/react-query'
import { Link, useSearchParams } from 'react-router'
import { api } from '../lib/api'
import { CLAIM_STATUSES, formatDate, formatMoney, statusLabel } from '../lib/format'
import type { ClaimPage, Payer } from '../lib/types'
import { Button, Card, EmptyState, ErrorNote, PageHeader, SkeletonRows, StatusChip, fieldClass } from '../components/ui'

export default function ClaimsPage() {
  const [params, setParams] = useSearchParams()
  const status = params.get('status') ?? ''
  const payerId = params.get('payerId') ?? ''
  const search = params.get('search') ?? ''
  const page = Number(params.get('page') ?? 1)

  const set = (key: string, value: string) => {
    const next = new URLSearchParams(params)
    if (value) next.set(key, value); else next.delete(key)
    if (key !== 'page') next.delete('page')       // a new filter starts on page 1
    setParams(next, { replace: true })
  }

  const payers = useQuery({ queryKey: ['payers'], queryFn: () => api<Payer[]>('/api/payers'), staleTime: 10 * 60_000 })
  const qs = new URLSearchParams({ page: String(page), pageSize: '15' })
  if (status) qs.set('status', status)
  if (payerId) qs.set('payerId', payerId)
  if (search) qs.set('search', search)
  const claims = useQuery({
    queryKey: ['claims', qs.toString()],
    queryFn: () => api<ClaimPage>(`/api/claims?${qs}`),
    placeholderData: keepPreviousData,
  })

  const pages = claims.data ? Math.max(1, Math.ceil(claims.data.total / claims.data.pageSize)) : 1
  const chip = (active: boolean) =>
    `rounded-full border px-3 py-1 text-sm ${active ? 'border-brand bg-brand text-on-brand' : 'border-line bg-surface hover:bg-sunken'}`

  return (
    <section>
      <PageHeader title="Claims" subtitle={claims.data ? `${claims.data.total} claims` : undefined} />

      <div className="mb-4 grid gap-3 sm:grid-cols-[1fr_14rem]">
        <input type="search" aria-label="Search by claim number" placeholder="Search claim number, e.g. CLM-2026-01001"
          defaultValue={search} onChange={e => set('search', e.target.value)} className={fieldClass} />
        <select aria-label="Payer" value={payerId} onChange={e => set('payerId', e.target.value)} className={fieldClass}>
          <option value="">All payers</option>
          {payers.data?.map(p => <option key={p.id} value={p.id}>{p.name}</option>)}
        </select>
      </div>
      <div className="mb-4 flex flex-wrap gap-2" role="group" aria-label="Filter by status">
        <button className={chip(status === '')} onClick={() => set('status', '')}>All</button>
        {CLAIM_STATUSES.map(s => <button key={s} className={chip(status === s)} onClick={() => set('status', s)}>{statusLabel(s)}</button>)}
      </div>

      {claims.error && <ErrorNote message={(claims.error as Error).message} />}
      {claims.isLoading && <SkeletonRows rows={8} />}
      {claims.data && claims.data.items.length === 0 && (
        <EmptyState title="No claims match" hint="Try a different status or payer, or clear the search."
          action={<Button variant="quiet" onClick={() => setParams({}, { replace: true })}>Clear filters</Button>} />
      )}

      {claims.data && claims.data.items.length > 0 && (
        <>
          {/* phones: one card per claim */}
          <ul className="space-y-3 md:hidden">
            {claims.data.items.map(c => (
              <li key={c.id}>
                <Link to={`/claims/${c.id}`} className="block rounded-card border border-line bg-surface p-4">
                  <div className="flex items-center justify-between gap-2">
                    <span className="font-medium">{c.claimNumber}</span><StatusChip status={c.status} />
                  </div>
                  <p className="mt-1 text-sm text-muted">{c.payer} · {formatDate(c.dateOfService)}</p>
                  <p className="mt-2 text-sm">Billed {formatMoney(c.billedAmount)} · Paid {formatMoney(c.paidAmount)}</p>
                </Link>
              </li>
            ))}
          </ul>
          {/* tablets and laptops: a table */}
          <Card className="hidden overflow-x-auto p-0 md:block">
            <table className="w-full text-left text-sm">
              <thead className="border-b border-line text-label uppercase tracking-wide text-muted">
                <tr><th className="p-3">Claim</th><th className="p-3">Payer</th><th className="p-3">Service date</th>
                  <th className="p-3 text-right">Billed</th><th className="p-3 text-right">Paid</th><th className="p-3">Status</th></tr>
              </thead>
              <tbody className="divide-y divide-line">
                {claims.data.items.map(c => (
                  <tr key={c.id} className="hover:bg-sunken">
                    <td className="p-3 font-medium"><Link to={`/claims/${c.id}`} className="text-brand hover:underline">{c.claimNumber}</Link></td>
                    <td className="p-3">{c.payer}</td>
                    <td className="p-3">{formatDate(c.dateOfService)}</td>
                    <td className="p-3 text-right tabular-nums">{formatMoney(c.billedAmount)}</td>
                    <td className="p-3 text-right tabular-nums">{formatMoney(c.paidAmount)}</td>
                    <td className="p-3"><StatusChip status={c.status} /></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </Card>
          <div className="mt-4 flex items-center justify-between text-sm">
            <Button variant="quiet" disabled={page <= 1} onClick={() => set('page', String(page - 1))}>Previous</Button>
            <span className="text-muted">Page {page} of {pages}</span>
            <Button variant="quiet" disabled={page >= pages} onClick={() => set('page', String(page + 1))}>Next</Button>
          </div>
        </>
      )}
    </section>
  )
}