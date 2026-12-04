import { useEffect, useState, type ReactNode } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError, api, apiBlob, apiPost } from '../lib/api'
import { formatDateTime, formatMoney } from '../lib/format'
import type { DocDetail, Extraction } from '../lib/types'
import { Button, Card, Chip, ErrorNote, PageHeader, Skeleton, StatusChip, fieldClass } from '../components/ui'

const REVIEW_THRESHOLD = 0.85   // keep equal to Ai:ReviewThreshold in the Documents service

type LineForm = { cpt: string; icd: string; units: string; charge: string }
type Form = {
  firstName: string; lastName: string; dob: string; memberId: string; payerName: string
  dateOfService: string; status: string; denialReason: string
  billed: string; allowed: string; paid: string; lines: LineForm[]
}

const text = (v: string | null | undefined) => v ?? ''
const num = (v: number | null | undefined) => (v == null ? '' : String(v))
const toNumber = (v: string) => (v.trim() === '' ? null : Number(v))

function toForm(x: Extraction | null): Form {
  return {
    firstName: text(x?.patient?.firstName), lastName: text(x?.patient?.lastName), dob: text(x?.patient?.dateOfBirth),
    memberId: text(x?.patient?.memberId), payerName: text(x?.payerName), dateOfService: text(x?.dateOfService),
    status: text(x?.status), denialReason: text(x?.denialReason),
    billed: num(x?.billedAmount), allowed: num(x?.allowedAmount), paid: num(x?.paidAmount),
    lines: (x?.lines ?? []).map(l => ({ cpt: text(l.cptCode), icd: (l.icdCodes ?? []).join(', '), units: num(l.units), charge: num(l.chargeAmount) })),
  }
}

function toExtraction(f: Form, original: Extraction | null): Extraction {
  return {
    patient: { firstName: f.firstName || null, lastName: f.lastName || null, dateOfBirth: f.dob || null, memberId: f.memberId || null },
    payerName: f.payerName || null,
    dateOfService: f.dateOfService || null,
    status: f.status || null,
    denialReason: f.status === 'Denied' ? f.denialReason || null : null,
    lines: f.lines.map(l => ({
      cptCode: l.cpt.trim() || null,
      icdCodes: l.icd.split(',').map(s => s.trim()).filter(Boolean),
      units: toNumber(l.units),
      chargeAmount: toNumber(l.charge),
    })),
    billedAmount: toNumber(f.billed),
    allowedAmount: f.status === 'Denied' ? null : toNumber(f.allowed),
    paidAmount: f.status === 'Denied' ? 0 : toNumber(f.paid),
    suspiciousInstructions: original?.suspiciousInstructions ?? false,
    confidence: original?.confidence ?? null,
  }
}

function Field({ label, flagged, children }: { label: string; flagged?: boolean; children: ReactNode }) {
  return (
    <label className={`block rounded-lg p-2 text-sm ${flagged ? 'bg-warn-soft ring-1 ring-warn/40' : ''}`}>
      <span className="mb-1 flex items-center justify-between text-label font-medium text-muted">
        {label}{flagged && <span className="text-warn">Check this</span>}
      </span>
      {children}
    </label>
  )
}

export default function ReviewPage() {
  const { id } = useParams()
  const doc = useQuery({ queryKey: ['document', id], queryFn: () => api<DocDetail>(`/api/documents/${id}`) })
  const file = useQuery({
    queryKey: ['document-file', id],
    // fetched as a blob because the gateway forbids framing its own URLs (X-Frame-Options DENY)
    queryFn: async () => URL.createObjectURL(await apiBlob(`/api/documents/${id}/file`)),
    staleTime: Infinity,
    gcTime: 0,
  })
  const url = file.data
  useEffect(() => () => { if (url) URL.revokeObjectURL(url) }, [url])

  if (doc.error) return <ErrorNote message={(doc.error as Error).message} />
  if (doc.isLoading || !doc.data) return <div className="space-y-4"><Skeleton className="h-8 w-64" /><Skeleton className="h-96 w-full" /></div>
  const d = doc.data

  return (
    <section>
      <Link to="/review" className="text-sm text-brand hover:underline">← Review queue</Link>
      <PageHeader title="Review document" subtitle={`${d.originalFileName} · uploaded ${formatDateTime(d.uploadedAt)} by ${d.uploadedBy}`} actions={<StatusChip status={d.status} />} />

      <div className="grid gap-4 lg:grid-cols-2">
        <Card title="Original document" className="lg:sticky lg:top-4 lg:self-start">
          {file.isLoading && <Skeleton className="h-96 w-full" />}
          {file.error && <ErrorNote message={(file.error as Error).message} />}
          <div data-private>{url && (d.contentType === 'application/pdf'
            ? <iframe title="Original document" src={url} className="h-[70vh] w-full rounded-lg border border-line" />
            : <img alt="Original document" src={url} className="max-h-[70vh] w-full rounded-lg border border-line object-contain" />)}</div>
        </Card>
        <ReviewForm key={d.id} doc={d} />
      </div>
    </section>
  )
}

function ReviewForm({ doc }: { doc: DocDetail }) {
  const [form, setForm] = useState<Form>(() => toForm(doc.extraction))
  const navigate = useNavigate()
  const qc = useQueryClient()
  const locked = doc.status !== 'NeedsReview'
  const conf = doc.extraction?.confidence ?? {}
  const low = (...keys: string[]) => keys.some(k => (conf[k] ?? 0) < REVIEW_THRESHOLD)
  const set = <K extends keyof Form>(key: K, value: Form[K]) => setForm(f => ({ ...f, [key]: value }))
  const setLine = (i: number, patch: Partial<LineForm>) => setForm(f => ({ ...f, lines: f.lines.map((l, n) => (n === i ? { ...l, ...patch } : l)) }))

  const lineTotal = form.lines.reduce((sum, l) => sum + (toNumber(l.charge) ?? 0) * (toNumber(l.units) ?? 0), 0)
  const mismatch = form.billed !== '' && Math.abs(lineTotal - Number(form.billed)) > 0.01

  const approve = useMutation({
    mutationFn: () => apiPost<{ claimId: number }>(`/api/documents/${doc.id}/approve`, toExtraction(form, doc.extraction)),
    onSuccess: async r => {
      await Promise.all(['documents', 'document', 'claims', 'summary'].map(k => qc.invalidateQueries({ queryKey: [k] })))
      navigate(`/claims/${r.claimId}`)
    },
  })
  const err = approve.error as ApiError | null

  return (
    <form onSubmit={e => { e.preventDefault(); approve.mutate() }} className="space-y-4">
      {doc.reviewReasons.length > 0 && (
        <Card title="Why this needs a person">
          <ul className="space-y-1 text-sm">{doc.reviewReasons.map(r => <li key={r} className="flex gap-2"><Chip tone="warn">!</Chip><span>{r}</span></li>)}</ul>
        </Card>
      )}
      {locked && (
        <p className="rounded-lg bg-info-soft px-4 py-3 text-sm text-info">
          {doc.status === 'Imported'
            ? <>Already imported{doc.reviewedBy ? ` after review by ${doc.reviewedBy}` : ''}. {doc.claimId && <Link className="font-medium underline" to={`/claims/${doc.claimId}`}>Open the claim</Link>}</>
            : 'Still being read. Reload in a moment.'}
        </p>
      )}

      <fieldset disabled={locked} className="space-y-4">
        <Card title="Patient and plan">
          <div data-private>
          <div className="grid gap-1 sm:grid-cols-2">
            <Field label="First name" flagged={low('patientName')}><input className={fieldClass} value={form.firstName} onChange={e => set('firstName', e.target.value)} /></Field>
            <Field label="Last name" flagged={low('patientName')}><input className={fieldClass} value={form.lastName} onChange={e => set('lastName', e.target.value)} /></Field>
            <Field label="Date of birth" flagged={low('dateOfBirth')}><input type="date" className={fieldClass} value={form.dob} onChange={e => set('dob', e.target.value)} /></Field>
            <Field label="Member ID" flagged={low('memberId')}><input className={fieldClass} value={form.memberId} onChange={e => set('memberId', e.target.value)} /></Field>
            <Field label="Payer" flagged={low('payerName')}><input className={fieldClass} value={form.payerName} onChange={e => set('payerName', e.target.value)} /></Field>
            <Field label="Date of service" flagged={low('dateOfService')}><input type="date" className={fieldClass} value={form.dateOfService} onChange={e => set('dateOfService', e.target.value)} /></Field>
          </div></div>
        </Card>

        <Card title="Service lines">
          <div className={`space-y-3 rounded-lg ${low('lines') ? 'bg-warn-soft p-2 ring-1 ring-warn/40' : ''}`}>
            {form.lines.map((l, i) => (
              <div key={i} className="grid grid-cols-2 gap-2 rounded-lg border border-line p-3 sm:grid-cols-[6rem_1fr_5rem_7rem_auto]">
                <input aria-label={`Line ${i + 1} CPT`} placeholder="CPT" className={`${fieldClass} font-mono`} value={l.cpt} onChange={e => setLine(i, { cpt: e.target.value })} />
                <input aria-label={`Line ${i + 1} ICD-10 codes`} placeholder="ICD-10, comma separated" className={`${fieldClass} col-span-2 font-mono sm:col-span-1`} value={l.icd} onChange={e => setLine(i, { icd: e.target.value })} />
                <input aria-label={`Line ${i + 1} units`} placeholder="Units" inputMode="numeric" className={fieldClass} value={l.units} onChange={e => setLine(i, { units: e.target.value })} />
                <input aria-label={`Line ${i + 1} charge per unit`} placeholder="Charge" inputMode="decimal" className={fieldClass} value={l.charge} onChange={e => setLine(i, { charge: e.target.value })} />
                <Button type="button" variant="quiet" aria-label={`Remove line ${i + 1}`} onClick={() => setForm(f => ({ ...f, lines: f.lines.filter((_, n) => n !== i) }))}>Remove</Button>
              </div>
            ))}
            <Button type="button" variant="quiet" onClick={() => setForm(f => ({ ...f, lines: [...f.lines, { cpt: '', icd: '', units: '1', charge: '' }] }))}>Add a line</Button>
          </div>
        </Card>

        <Card title="Money and outcome">
          <div className="grid gap-1 sm:grid-cols-2">
            <Field label="Status" flagged={low('status')}>
              <select className={fieldClass} value={form.status} onChange={e => set('status', e.target.value)}>
                <option value="">Choose…</option><option value="Paid">Paid</option><option value="PartiallyPaid">Partly paid</option><option value="Denied">Denied</option>
              </select>
            </Field>
            {form.status === 'Denied' && <Field label="Denial reason"><input className={fieldClass} placeholder="CO-16 Missing information" value={form.denialReason} onChange={e => set('denialReason', e.target.value)} /></Field>}
            <Field label="Billed total" flagged={low('billedAmount')}><input inputMode="decimal" className={fieldClass} value={form.billed} onChange={e => set('billed', e.target.value)} /></Field>
            {form.status !== 'Denied' && <>
              <Field label="Allowed" flagged={low('allowedAmount')}><input inputMode="decimal" className={fieldClass} value={form.allowed} onChange={e => set('allowed', e.target.value)} /></Field>
              <Field label="Paid" flagged={low('paidAmount')}><input inputMode="decimal" className={fieldClass} value={form.paid} onChange={e => set('paid', e.target.value)} /></Field>
            </>}
          </div>
          {mismatch && (
            <p className="mt-2 flex flex-wrap items-center gap-2 text-sm text-warn">
              The lines add up to {formatMoney(lineTotal)}, not {formatMoney(Number(form.billed))}.
              <Button type="button" variant="quiet" onClick={() => set('billed', lineTotal.toFixed(2))}>Use line total</Button>
            </p>
          )}
        </Card>
      </fieldset>

      {err && <ErrorNote message={err.message} details={err.details} />}
      {!locked && (
        <div className="sticky bottom-16 flex justify-end md:bottom-0">
          <Button type="submit" disabled={approve.isPending}>{approve.isPending ? 'Saving…' : 'Approve and create claim'}</Button>
        </div>
      )}
    </form>
  )
}