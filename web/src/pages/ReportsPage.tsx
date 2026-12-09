import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router'
import { api } from '../lib/api'
import { canEdit, useAuth } from '../lib/session'
import { formatMoney, formatMoneyIn, statusLabel, type Tone } from '../lib/format'
import type { LedgerCheck, ReconciliationReport, ReconRow } from '../lib/types'
import { Card, Chip, EmptyState, ErrorNote, PageHeader, Skeleton, fieldClass } from '../components/ui'

const STATES = ['All', 'Check', 'Patient owes', 'Settled', 'Denied', 'Pending'] as const
const stateTone: Record<ReconRow['state'], Tone> = {
  Check: 'bad', 'Patient owes': 'warn', Settled: 'ok', Denied: 'bad', Pending: 'info',
}

function Tile({ label, value, hint }: { label: string; value: string; hint?: string }) {
  return (
    <Card>
      <p className="text-label text-muted">{label}</p>
      <p className="mt-1 text-2xl font-semibold tabular-nums">{value}</p>
      {hint && <p className="mt-1 text-xs text-muted">{hint}</p>}
    </Card>
  )
}

function LedgerCard() {
  const ledger = useQuery({ queryKey: ['ledger-check'], queryFn: () => api<LedgerCheck>('/api/payments/reconciliation') })
  const l = ledger.data
  return (
    <Card title="Payment ledgers: Payments service vs Claims service">
      {ledger.error && <ErrorNote message={(ledger.error as Error).message} />}
      {!l && !ledger.error && <Skeleton className="h-10 w-full" />}
      {l && (
        <>
          <p className="text-sm">
            {l.differences.length === 0
              ? <Chip tone="ok">Matched</Chip>
              : <Chip tone="bad">{l.differences.length} to look at</Chip>}
            <span className="ml-2 text-muted">
              {l.paymentsCount} payments recorded by Payments ({formatMoney(l.paymentsTotal)}) · {l.claimsCount} applied on claims ({formatMoney(l.claimsTotal)})
            </span>
          </p>
          {l.differences.length > 0 && (
            <ul className="mt-3 space-y-1 text-sm">
              {l.differences.map(d => (
                <li key={`${d.paymentId}-${d.problem}`} className="flex flex-wrap gap-2">
                  <span className="font-mono">{d.paymentId}</span>
                  <Link className="text-brand hover:underline" to={`/claims/${d.claimId}`}>claim {d.claimId}</Link>
                  <span>{d.problem === 'missing-in-claims' ? 'recorded by Payments, not applied on the claim'
                    : d.problem === 'missing-in-payments' ? 'applied on the claim, not recorded by Payments'
                    : `amounts differ (${d.paymentsAmount == null ? '—' : formatMoneyIn(d.paymentsAmount, 'USD')} vs ${d.claimsAmount == null ? '—' : formatMoneyIn(d.claimsAmount, 'USD')})`}</span>
                </li>
              ))}
            </ul>
          )}
        </>
      )}
    </Card>
  )
}

export default function ReportsPage() {
  const { user } = useAuth()
  const [state, setState] = useState<(typeof STATES)[number]>('All')
  const report = useQuery({ queryKey: ['reconciliation'], queryFn: () => api<ReconciliationReport>('/api/claims/reports/reconciliation') })
  const t = report.data?.totals
  const rows = (report.data?.rows ?? []).filter(r => state === 'All' || r.state === state)

  return (
    <section className="space-y-4">
      <PageHeader title="Reconciliation" subtitle="Billed vs collected, claim by claim · fake demo data" />
      {report.error && <ErrorNote message={(report.error as Error).message} />}

      <div className="grid grid-cols-2 gap-3 lg:grid-cols-3">
        {!t ? Array.from({ length: 6 }, (_, i) => <Skeleton key={i} className="h-24 w-full" />) : <>
          <Tile label="Billed" value={formatMoney(t.billed)} hint={`${t.claims} claims`} />
          <Tile label="Contract adjustments" value={formatMoney(t.adjustments)} hint="Billed minus allowed, on paid claims" />
          <Tile label="Allowed" value={formatMoney(t.allowed)} hint="Paid and partly paid claims" />
          <Tile label="Collected" value={formatMoney(t.collected)} hint={`Insurer ${formatMoney(t.insurerPaid)} · patients ${formatMoney(t.patientPaid)}`} />
          <Tile label="Patients still owe" value={formatMoney(t.openBalance)} />
          <Tile label="Denied, not collected" value={formatMoney(t.deniedBilled)} hint={`${formatMoney(t.pendingBilled)} still pending`} />
        </>}
      </div>

      {canEdit(user) && <LedgerCard />}

      <Card title="Claims" className="overflow-x-auto">
        <div className="mb-3 flex flex-wrap items-center gap-3">
          <label className="text-sm text-muted" htmlFor="recon-state">Show</label>
          <select id="recon-state" className={fieldClass} value={state} onChange={e => setState(e.target.value as (typeof STATES)[number])}>
            {STATES.map(s => <option key={s}>{s}</option>)}
          </select>
          {t && t.checks > 0 && <span className="text-sm text-bad">{t.checks} claim(s) do not add up and need a look.</span>}
        </div>
        {report.data && rows.length === 0 ? <EmptyState title="No claims in this view" /> : (
          <table className="w-full text-left text-sm">
            <thead className="text-label uppercase tracking-wide text-muted">
              <tr>
                <th className="py-2 pr-3">Claim</th><th className="pr-3">Payer</th><th className="pr-3">Status</th>
                <th className="pr-3 text-right">Billed</th><th className="pr-3 text-right">Allowed</th>
                <th className="pr-3 text-right">Insurer paid</th><th className="pr-3 text-right">Patient paid</th>
                <th className="pr-3 text-right">Patient owes</th><th>State</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-line">
              {rows.map(r => (
                <tr key={r.claimId}>
                  <td className="py-2 pr-3"><Link className="text-brand hover:underline" to={`/claims/${r.claimId}`}>{r.claimNumber}</Link></td>
                  <td className="pr-3">{r.payer}</td>
                  <td className="pr-3">{statusLabel(r.status)}</td>
                  <td className="pr-3 text-right tabular-nums">{formatMoney(r.billed)}</td>
                  <td className="pr-3 text-right tabular-nums">{formatMoney(r.allowed)}</td>
                  <td className="pr-3 text-right tabular-nums">{formatMoney(r.insurerPaid)}</td>
                  <td className="pr-3 text-right tabular-nums">{formatMoney(r.patientPaid)}</td>
                  <td className="pr-3 text-right tabular-nums">{formatMoney(r.openBalance)}</td>
                  <td><Chip tone={stateTone[r.state]}>{r.state}</Chip></td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
        {report.data?.truncated && <p className="mt-3 text-sm text-muted">Showing the first 500 claims.</p>}
        <p className="mt-3 text-xs text-muted">Patient payments taken in Razorpay test mode are counted at face value, whatever the test currency.</p>
      </Card>
    </section>
  )
}
