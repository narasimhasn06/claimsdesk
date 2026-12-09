import { useQuery } from '@tanstack/react-query'
import { Link, useParams } from 'react-router'
import { api } from '../lib/api'
import { formatDate, formatDateTime, formatMoney, statusLabel } from '../lib/format'
import type { ClaimDetail } from '../lib/types'
import { Card, Chip, ErrorNote, PageHeader, Skeleton, StatusChip } from '../components/ui'
import ChangeStatus from '../components/ChangeStatus'
import { canEdit, useAuth } from '../lib/session'
import PatientPaymentCard from '../components/PatientPaymentCard'

const Stat = ({ label, value }: { label: string; value: string }) => (
  <div><dt className="text-label text-muted">{label}</dt><dd className="text-lg font-semibold tabular-nums">{value}</dd></div>
)

export default function ClaimDetailPage() {
  const { id } = useParams()
  const { user } = useAuth()
  const { data: c, isLoading, error } = useQuery({ queryKey: ['claim', id], queryFn: () => api<ClaimDetail>(`/api/claims/${id}`) })

  if (error) return <ErrorNote message={(error as Error).message} />
  if (isLoading || !c) return <div className="space-y-4"><Skeleton className="h-8 w-64" /><Skeleton className="h-32 w-full" /><Skeleton className="h-48 w-full" /></div>

  return (
    <section className="space-y-4">
      <Link to="/claims" className="text-sm text-brand hover:underline">← All claims</Link>
      <PageHeader title={c.claimNumber} subtitle={`${c.payer} · service date ${formatDate(c.dateOfService)}`} actions={
        <div className="flex flex-wrap items-center gap-2">
          <StatusChip status={c.status} />
          {c.patientBalance === 0 && c.patientPaidAmount > 0 && <Chip tone="ok">Patient paid in full</Chip>}
        </div>
      } />

      <Card>
        <dl className="grid grid-cols-2 gap-4 sm:grid-cols-4">
          <Stat label="Billed" value={formatMoney(c.billedAmount)} />
          <Stat label="Allowed" value={formatMoney(c.allowedAmount)} />
          <Stat label="Paid" value={formatMoney(c.paidAmount)} />
          <Stat label="Denial reason" value={c.denialReason ?? '—'} />
        </dl>
      </Card>

      <div data-private>
        <div className="grid gap-4 lg:grid-cols-2">
          <Card title="Patient">
            {c.patient
              ? <p>{c.patient.firstName} {c.patient.lastName}<br /><span className="text-sm text-muted">Born {formatDate(c.patient.dateOfBirth)} · Member {c.patient.memberId}</span></p>
              : <p className="text-sm text-muted">Patient details are hidden for your role.</p>}
          </Card>
          <Card title="Status history">
            <ol className="space-y-2 text-sm">
              {c.history.map((h, i) => (
                <li key={i} className="flex flex-wrap justify-between gap-2">
                  <span>{h.fromStatus ? `${statusLabel(h.fromStatus)} → ` : ''}<strong>{statusLabel(h.toStatus)}</strong>{h.note ? ` — ${h.note}` : ''}</span>
                  <span className="text-muted">{h.changedBy} · {formatDateTime(h.changedAt)}</span>
                </li>
              ))}
            </ol>
          </Card>
        </div>
      </div>

      {canEdit(user) && <ChangeStatus key={c.status} claimId={c.id} status={c.status} billed={c.billedAmount} />}
      {canEdit(user) && <PatientPaymentCard claimId={c.id} balance={c.patientBalance} paid={c.patientPaidAmount} />}

      <Card title="Service lines" className="overflow-x-auto">
        <table className="w-full text-left text-sm">
          <thead className="text-label uppercase tracking-wide text-muted">
            <tr><th className="py-2 pr-3">#</th><th className="pr-3">CPT</th><th className="pr-3">ICD-10</th><th className="pr-3 text-right">Units</th><th className="text-right">Charge</th></tr>
          </thead>
          <tbody className="divide-y divide-line">
            {c.lines.map(l => (
              <tr key={l.lineNumber}>
                <td className="py-2 pr-3">{l.lineNumber}</td><td className="pr-3 font-mono">{l.cptCode}</td>
                <td className="pr-3 font-mono">{l.icdCodes.join(', ')}</td>
                <td className="pr-3 text-right tabular-nums">{l.units}</td><td className="text-right tabular-nums">{formatMoney(l.chargeAmount)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </Card>
    </section>
  )
}