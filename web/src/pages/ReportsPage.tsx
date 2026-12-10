import { useState } from 'react'
import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { Link } from 'react-router'
import { Bar, BarChart, CartesianGrid, Legend, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { api } from '../lib/api'
import { canEdit, useAuth } from '../lib/session'
import { formatMoney, formatMoneyIn, statusLabel, type Tone } from '../lib/format'
import { PRESETS, downloadReport, filterQuery, presetRange, rangeProblem, type Preset, type ReportFilters } from '../lib/reports'
import type { CollectionsReport, DenialReport, LedgerCheck, Payer, ReconciliationReport, ReconRow } from '../lib/types'
import { Button, Card, Chip, EmptyState, ErrorNote, PageHeader, Skeleton, fieldClass } from '../components/ui'

const STATES = ['All', 'Check', 'Patient owes', 'Settled', 'Denied', 'Pending'] as const
const stateTone: Record<ReconRow['state'], Tone> = {
  Check: 'bad', 'Patient owes': 'warn', Settled: 'ok', Denied: 'bad', Pending: 'info',
}

const compactMoney = (v: number) => (v >= 1000 ? `$${Math.round(v / 1000)}k` : `$${Math.round(v)}`)
const axis = { fontSize: 12, fill: 'var(--muted)' }
const tooltip = {
  contentStyle: { background: 'var(--surface)', border: '1px solid var(--line)', borderRadius: 8, color: 'var(--ink)' },
  itemStyle: { color: 'var(--ink)' },
  labelStyle: { color: 'var(--muted)' },
  cursor: { fill: 'var(--sunken)' },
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
    <Card title="Payment ledgers: Payments service vs Claims service (all dates, not filtered)">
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

function CollectionsCard({ data, loading }: { data?: CollectionsReport; loading: boolean }) {
  const empty = !!data && data.perDay.every(d => d.insurer + d.patient === 0)
  return (
    <Card title="Money collected, by payment date">
      {loading && !data ? <Skeleton className="h-64 w-full" /> : empty || !data ? (
        <EmptyState title="Nothing collected in this range" />
      ) : (
        <>
          <p className="mb-2 text-sm text-muted">
            Insurers {formatMoney(data.totalInsurer)} · patients {formatMoney(data.totalPatient)}
          </p>
          <div className="h-64" role="img" aria-label="Collections by day">
            <ResponsiveContainer>
              <BarChart data={data.perDay.map(d => ({ ...d, label: d.day.slice(5) }))} margin={{ left: 0, right: 8 }}>
                <CartesianGrid vertical={false} stroke="var(--line)" />
                <XAxis dataKey="label" tick={axis} stroke="var(--line)" interval="preserveStartEnd" />
                <YAxis tick={axis} stroke="var(--line)" width={44} tickFormatter={compactMoney} />
                <Tooltip {...tooltip} formatter={(v) => formatMoney(Number(v))} />
                <Legend wrapperStyle={{ fontSize: 12, color: 'var(--muted)' }} />
                <Bar dataKey="insurer" name="Insurer" stackId="c" fill="var(--chart-1)" />
                <Bar dataKey="patient" name="Patients" stackId="c" fill="var(--chart-2)" radius={[4, 4, 0, 0]} />
              </BarChart>
            </ResponsiveContainer>
          </div>
        </>
      )}
    </Card>
  )
}

function DenialsCard({ data, loading }: { data?: DenialReport; loading: boolean }) {
  return (
    <Card title="Denials in the range, by reason code">
      {loading && !data ? <Skeleton className="h-64 w-full" /> : !data || data.reasons.length === 0 ? (
        <EmptyState title="No denials in this range" />
      ) : (
        <>
          <p className="mb-2 text-sm text-muted">{data.total} denied claim{data.total === 1 ? '' : 's'}</p>
          <ul className="divide-y divide-line text-sm">
            {data.reasons.map(g => (
              <li key={g.code} className="py-2">
                <p className="flex flex-wrap items-baseline gap-2">
                  <Chip tone="bad">{g.code}</Chip>
                  <span className="font-medium tabular-nums">{g.count}</span>
                  <span className="text-muted">{g.reason}</span>
                </p>
                <p className="mt-1 flex flex-wrap gap-x-3 gap-y-1">
                  {g.claims.map(c => (
                    <Link key={c.id} className="whitespace-nowrap text-brand hover:underline" to={`/claims/${c.id}`}>{c.claimNumber}</Link>
                  ))}
                  {g.count > g.claims.length && <span className="text-muted">+{g.count - g.claims.length} more</span>}
                </p>
              </li>
            ))}
          </ul>
        </>
      )}
    </Card>
  )
}

export default function ReportsPage() {
  const { user } = useAuth()
  const [preset, setPreset] = useState<Preset>('30d')
  const [range, setRange] = useState(() => presetRange('30d'))
  const [payerId, setPayerId] = useState('')
  const [state, setState] = useState<(typeof STATES)[number]>('All')
  const [busy, setBusy] = useState<'pdf' | 'xlsx' | null>(null)
  const [downloadError, setDownloadError] = useState<string | null>(null)

  const problem = rangeProblem(range.from, range.to)
  const filters: ReportFilters = { ...range, payerId }
  const qs = filterQuery(filters)

  const payers = useQuery({ queryKey: ['payers'], queryFn: () => api<Payer[]>('/api/payers'), staleTime: 10 * 60_000 })
  const report = useQuery({
    queryKey: ['reconciliation', qs], enabled: !problem, placeholderData: keepPreviousData,
    queryFn: () => api<ReconciliationReport>(`/api/claims/reports/reconciliation?${qs}`),
  })
  const collections = useQuery({
    queryKey: ['collections', 'range', qs], enabled: !problem, placeholderData: keepPreviousData,
    queryFn: () => api<CollectionsReport>(`/api/claims/reports/collections?${qs}`),
  })
  const denials = useQuery({
    queryKey: ['denials', qs], enabled: !problem, placeholderData: keepPreviousData,
    queryFn: () => api<DenialReport>(`/api/claims/reports/denials?${qs}`),
  })

  const t = report.data?.totals
  const rows = (report.data?.rows ?? []).filter(r => state === 'All' || r.state === state)

  const pickPreset = (p: Preset) => {
    setPreset(p)
    if (p !== 'custom') setRange(presetRange(p))
  }
  const setDate = (key: 'from' | 'to', value: string) => {
    setPreset('custom')
    setRange(r => ({ ...r, [key]: value }))
  }
  const exportAs = async (format: 'pdf' | 'xlsx') => {
    setBusy(format)
    setDownloadError(null)
    try {
      await downloadReport(format, filters)
    } catch (e) {
      setDownloadError((e as Error).message)
    } finally {
      setBusy(null)
    }
  }

  return (
    <section className="space-y-4">
      <PageHeader
        title="Reports"
        subtitle="Billed vs collected, denials and collections · fake demo data"
        actions={
          <div className="flex flex-wrap gap-2">
            <Button variant="quiet" disabled={!!problem || busy !== null} onClick={() => void exportAs('pdf')}>
              {busy === 'pdf' ? 'Preparing PDF…' : 'Download PDF'}
            </Button>
            <Button variant="quiet" disabled={!!problem || busy !== null} onClick={() => void exportAs('xlsx')}>
              {busy === 'xlsx' ? 'Preparing Excel…' : 'Download Excel'}
            </Button>
          </div>
        }
      />
      {downloadError && <ErrorNote message={downloadError} />}

      <Card>
        <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
          <label className="text-sm">
            <span className="mb-1 block text-muted">Range</span>
            <select className={`${fieldClass} w-full`} value={preset} onChange={e => pickPreset(e.target.value as Preset)}>
              {PRESETS.map(p => <option key={p.id} value={p.id}>{p.label}</option>)}
            </select>
          </label>
          <label className="text-sm">
            <span className="mb-1 block text-muted">From</span>
            <input type="date" className={`${fieldClass} w-full`} value={range.from} onChange={e => setDate('from', e.target.value)} />
          </label>
          <label className="text-sm">
            <span className="mb-1 block text-muted">To</span>
            <input type="date" className={`${fieldClass} w-full`} value={range.to} onChange={e => setDate('to', e.target.value)} />
          </label>
          <label className="text-sm">
            <span className="mb-1 block text-muted">Payer</span>
            <select className={`${fieldClass} w-full`} value={payerId} onChange={e => setPayerId(e.target.value)}>
              <option value="">All payers</option>
              {payers.data?.map(p => <option key={p.id} value={p.id}>{p.name}</option>)}
            </select>
          </label>
        </div>
        <p className="mt-3 text-xs text-muted">
          Claims are counted by the day they were received, denials by the day they were denied, and collections by the day the money arrived.
        </p>
        {problem && <p role="alert" className="mt-2 text-sm text-bad">{problem}</p>}
      </Card>

      {report.error && <ErrorNote message={(report.error as Error).message} />}

      <div className="grid grid-cols-2 gap-3 lg:grid-cols-3" aria-busy={report.isFetching}>
        {!t ? Array.from({ length: 6 }, (_, i) => <Skeleton key={i} className="h-24 w-full" />) : <>
          <Tile label="Billed" value={formatMoney(t.billed)} hint={`${t.claims} claims`} />
          <Tile label="Contract adjustments" value={formatMoney(t.adjustments)} hint="Billed minus allowed, on paid claims" />
          <Tile label="Allowed" value={formatMoney(t.allowed)} hint="Paid and partly paid claims" />
          <Tile label="Collected" value={formatMoney(t.collected)} hint={`Insurer ${formatMoney(t.insurerPaid)} · patients ${formatMoney(t.patientPaid)}`} />
          <Tile label="Patients still owe" value={formatMoney(t.openBalance)} />
          <Tile label="Denied, not collected" value={formatMoney(t.deniedBilled)} hint={`${formatMoney(t.pendingBilled)} still pending`} />
        </>}
      </div>

      <div className="grid gap-4 lg:grid-cols-2">
        <CollectionsCard data={collections.data} loading={collections.isLoading} />
        <DenialsCard data={denials.data} loading={denials.isLoading} />
      </div>
      {(collections.error || denials.error) && (
        <ErrorNote message={((collections.error ?? denials.error) as Error).message} />
      )}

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
        {report.data?.truncated && <p className="mt-3 text-sm text-muted">Showing the first 500 claims. The Excel file holds up to 5,000.</p>}
        <p className="mt-3 text-xs text-muted">Patient payments taken in Razorpay test mode are counted at face value, whatever the test currency.</p>
      </Card>
    </section>
  )
}
