import { useState, type FormEvent } from 'react'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { apiAction, ApiError } from '../lib/api'
import { statusLabel } from '../lib/format'
import { Button, Card, ErrorNote, fieldClass } from './ui'

// Mirrors ClaimRules.Next in the Claims service. The server checks every move again.
const NEXT: Record<string, string[]> = {
  Submitted: ['InReview', 'Denied'],
  InReview: ['Paid', 'PartiallyPaid', 'Denied'],
  PartiallyPaid: ['Paid', 'InReview'],
  Denied: ['InReview'],
  Paid: [],
}

export default function ChangeStatus({ claimId, status, billed }: { claimId: number; status: string; billed: number }) {
  const options = NEXT[status] ?? []
  const [to, setTo] = useState('')
  const [reason, setReason] = useState('')
  const [allowed, setAllowed] = useState('')
  const [paid, setPaid] = useState('')
  const [note, setNote] = useState('')
  const needsAmounts = to === 'Paid' || to === 'PartiallyPaid'
  const qc = useQueryClient()

  const save = useMutation({
    mutationFn: () => apiAction(`/api/claims/${claimId}/status`, {
      status: to,
      denialReason: to === 'Denied' ? reason.trim() : null,
      allowedAmount: needsAmounts ? Number(allowed) : null,
      paidAmount: needsAmounts ? Number(paid) : null,
      note: note.trim() || null,
    }),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['claim', String(claimId)] })
      void qc.invalidateQueries({ queryKey: ['claims'] })
    },
  })

  if (options.length === 0) return null      // Paid is final

  function submit(e: FormEvent) {
    e.preventDefault()
    save.mutate()
  }

  const err = save.error as ApiError | null
  return (
    <Card title="Change status">
      <form onSubmit={submit} className="grid gap-3 sm:grid-cols-2">
        <label className="text-sm">New status (now: {statusLabel(status)})
          <select className={fieldClass} value={to} required onChange={e => setTo(e.target.value)}>
            <option value="" disabled>Choose a new status…</option>
            {options.map(o => <option key={o} value={o}>{statusLabel(o)}</option>)}
          </select>
        </label>
        {to === 'Denied' && (
          <label className="text-sm">Denial reason
            <input className={fieldClass} required maxLength={200} placeholder="CO-16 Missing information"
              value={reason} onChange={e => setReason(e.target.value)} />
          </label>
        )}
        {needsAmounts && (
          <>
            <label className="text-sm">Allowed amount
              <input className={fieldClass} type="number" required min={0} max={billed} step="0.01"
                value={allowed} onChange={e => setAllowed(e.target.value)} />
            </label>
            <label className="text-sm">Paid amount
              <input className={fieldClass} type="number" required min={0} max={billed} step="0.01"
                value={paid} onChange={e => setPaid(e.target.value)} />
            </label>
          </>
        )}
        <label className="text-sm sm:col-span-2">Note (optional)
          <input className={fieldClass} maxLength={500} value={note} onChange={e => setNote(e.target.value)} />
        </label>
        {err && <div className="sm:col-span-2"><ErrorNote message={err.message} details={err.details} /></div>}
        <div className="sm:col-span-2">
          <Button disabled={save.isPending || !to}>{save.isPending ? 'Saving…' : 'Save status'}</Button>
        </div>
      </form>
    </Card>
  )
}