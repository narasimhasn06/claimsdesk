import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router'
import { Bar, BarChart, CartesianGrid, Cell, Legend, Pie, PieChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { api } from '../lib/api'
import { canEdit, useAuth } from '../lib/session'
import { formatMoney, statusLabel } from '../lib/format'
import type { ClaimSummary, CollectionsReport, DocRow } from '../lib/types'
import { Card, EmptyState, ErrorNote, PageHeader, Skeleton } from '../components/ui'

const statusColor: Record<string, string> = {
  Paid: 'var(--ok)', PartiallyPaid: 'var(--chart-2)', Denied: 'var(--bad)', InReview: 'var(--info)', Submitted: 'var(--muted)',
}
const compactMoney = (v: number) => (v >= 1000 ? `$${Math.round(v / 1000)}k` : `$${Math.round(v)}`)
const axis = { fontSize: 12, fill: 'var(--muted)' }
const tooltip = {
  contentStyle: { background: 'var(--surface)', border: '1px solid var(--line)', borderRadius: 8, color: 'var(--ink)' },
  itemStyle: { color: 'var(--ink)' },
  labelStyle: { color: 'var(--muted)' },
  cursor: { fill: 'var(--sunken)' },
}

function Tile({ label, value, to }: { label: string; value: string; to?: string }) {
  const body = (
    <Card className={to ? 'hover:bg-sunken' : ''}>
      <p className="text-label text-muted">{label}</p>
      <p className="mt-1 text-2xl font-semibold tabular-nums">{value}</p>
    </Card>
  )
  return to ? <Link to={to}>{body}</Link> : body
}

function ChartCard({ title, empty, children }: { title: string; empty: boolean; children: React.ReactNode }) {
  return (
    <Card title={title}>
      {empty ? <EmptyState title="No data yet" /> : <div className="h-64" role="img" aria-label={title}>{children}</div>}
    </Card>
  )
}

export default function DashboardPage() {
  const { user } = useAuth()
  const summary = useQuery({ queryKey: ['summary'], queryFn: () => api<ClaimSummary>('/api/claims/summary') })
  const queue = useQuery({
    queryKey: ['documents', 'NeedsReview'],
    queryFn: () => api<DocRow[]>('/api/documents?status=NeedsReview'),
    enabled: canEdit(user),                // Viewers can't read documents
  })
  const collections = useQuery({ queryKey: ['collections'], queryFn: () => api<CollectionsReport>('/api/claims/reports/collections?days=30') })
  const s = summary.data
  const col = collections.data

  return (
    <section>
      <PageHeader title="Dashboard" subtitle="Summit Billing Partners · fake demo data" />
      {summary.error && <ErrorNote message={(summary.error as Error).message} />}

      <div className="mb-4 grid grid-cols-2 gap-3 lg:grid-cols-5">
        {!s ? Array.from({ length: 4 }, (_, i) => <Skeleton key={i} className="h-24 w-full" />) : <>
          <Tile label="Claims" value={String(s.total)} to="/claims" />
          <Tile label="Billed" value={formatMoney(s.billed)} />
          <Tile label="Paid" value={formatMoney(s.paid)} />
          <Tile label="Collected, 30 days" value={col ? formatMoney(col.totalInsurer + col.totalPatient) : '…'} to="/reports" />
          {canEdit(user) && <Tile label="Waiting for review" value={queue.data ? String(queue.data.length) : '…'} to="/review" />}
        </>}
      </div>

      {!s ? <div className="grid gap-4 lg:grid-cols-2">{Array.from({ length: 4 }, (_, i) => <Skeleton key={i} className="h-72 w-full" />)}</div> : (
        <div className="grid gap-4 lg:grid-cols-2">
          <ChartCard title="Claims by status" empty={s.total === 0}>
            <ResponsiveContainer>
              <PieChart>
                <Pie data={s.byStatus.map(x => ({ ...x, name: statusLabel(x.status) }))} dataKey="count" nameKey="name" innerRadius={55} outerRadius={90} stroke="var(--surface)">
                  {s.byStatus.map(x => <Cell key={x.status} fill={statusColor[x.status]} />)}
                </Pie>
                <Tooltip {...tooltip} />
                <Legend wrapperStyle={{ fontSize: 12, color: 'var(--muted)' }} />
              </PieChart>
            </ResponsiveContainer>
          </ChartCard>

          <ChartCard title="Top denial reasons" empty={s.denialReasons.length === 0}>
            <ResponsiveContainer>
              <BarChart data={s.denialReasons.map(d => ({ ...d, code: d.reason.split(' ')[0] }))} layout="vertical" margin={{ left: 8, right: 16 }}>
                <CartesianGrid horizontal={false} stroke="var(--line)" />
                <XAxis type="number" allowDecimals={false} tick={axis} stroke="var(--line)" />
                <YAxis type="category" dataKey="code" width={56} tick={axis} stroke="var(--line)" />
                <Tooltip {...tooltip} labelFormatter={(_, p) => p?.[0]?.payload?.reason ?? ''} />
                <Bar dataKey="count" name="Claims" fill="var(--bad)" radius={[0, 4, 4, 0]} />
              </BarChart>
            </ResponsiveContainer>
          </ChartCard>

          <ChartCard title="Billed vs paid by payer" empty={s.byPayer.length === 0}>
            <ResponsiveContainer>
              <BarChart data={s.byPayer} margin={{ left: 8, right: 8 }}>
                <CartesianGrid vertical={false} stroke="var(--line)" />
                <XAxis dataKey="payer" tick={axis} stroke="var(--line)" tickFormatter={(v: string) => v.split(' ')[0]} />
                <YAxis tick={axis} stroke="var(--line)" tickFormatter={(v: number) => `$${Math.round(v / 1000)}k`} width={44} />
                <Tooltip {...tooltip} formatter={(v) => formatMoney(Number(v))} />
                <Legend wrapperStyle={{ fontSize: 12, color: 'var(--muted)' }} />
                <Bar dataKey="billed" name="Billed" fill="var(--chart-3)" radius={[4, 4, 0, 0]} />
                <Bar dataKey="paid" name="Paid" fill="var(--chart-1)" radius={[4, 4, 0, 0]} />
              </BarChart>
            </ResponsiveContainer>
          </ChartCard>

          <ChartCard title="Claims received per day (last 14 days)" empty={s.perDay.every(d => d.count === 0)}>
            <ResponsiveContainer>
              <BarChart data={s.perDay.map(d => ({ ...d, label: d.day.slice(5) }))} margin={{ left: 0, right: 8 }}>
                <CartesianGrid vertical={false} stroke="var(--line)" />
                <XAxis dataKey="label" tick={axis} stroke="var(--line)" interval="preserveStartEnd" />
                <YAxis allowDecimals={false} tick={axis} stroke="var(--line)" width={28} />
                <Tooltip {...tooltip} />
                <Bar dataKey="count" name="Claims" fill="var(--chart-1)" radius={[4, 4, 0, 0]} />
              </BarChart>
            </ResponsiveContainer>
          </ChartCard>

          <ChartCard title="Collections by day (last 30 days)" empty={!col || col.perDay.every(d => d.insurer + d.patient === 0)}>
            <ResponsiveContainer>
              <BarChart data={(col?.perDay ?? []).map(d => ({ ...d, label: d.day.slice(5) }))} margin={{ left: 0, right: 8 }}>
                <CartesianGrid vertical={false} stroke="var(--line)" />
                <XAxis dataKey="label" tick={axis} stroke="var(--line)" interval="preserveStartEnd" />
                <YAxis tick={axis} stroke="var(--line)" width={44} tickFormatter={compactMoney} />
                <Tooltip {...tooltip} formatter={(v) => formatMoney(Number(v))} />
                <Legend wrapperStyle={{ fontSize: 12, color: 'var(--muted)' }} />
                <Bar dataKey="insurer" name="Insurer" stackId="c" fill="var(--chart-1)" />
                <Bar dataKey="patient" name="Patients" stackId="c" fill="var(--chart-2)" radius={[4, 4, 0, 0]} />
              </BarChart>
            </ResponsiveContainer>
          </ChartCard>

          <ChartCard title="Collected by payer (last 30 days)" empty={!col || col.byPayer.length === 0}>
            <ResponsiveContainer>
              <BarChart data={col?.byPayer ?? []} margin={{ left: 8, right: 8 }}>
                <CartesianGrid vertical={false} stroke="var(--line)" />
                <XAxis dataKey="payer" tick={axis} stroke="var(--line)" tickFormatter={(v: string) => v.split(' ')[0]} />
                <YAxis tick={axis} stroke="var(--line)" width={44} tickFormatter={compactMoney} />
                <Tooltip {...tooltip} formatter={(v) => formatMoney(Number(v))} />
                <Legend wrapperStyle={{ fontSize: 12, color: 'var(--muted)' }} />
                <Bar dataKey="insurer" name="Insurer" stackId="p" fill="var(--chart-1)" />
                <Bar dataKey="patient" name="Patients" stackId="p" fill="var(--chart-2)" radius={[4, 4, 0, 0]} />
              </BarChart>
            </ResponsiveContainer>
          </ChartCard>
        </div>
      )}
    </section>
  )
}