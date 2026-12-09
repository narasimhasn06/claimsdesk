import { useEffect, useRef, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, apiPost, type ApiError } from '../lib/api'
import { formatDateTime, formatMoney, formatMoneyIn, type Tone } from '../lib/format'
import type { ReceiptRow } from '../lib/types'
import { Button, Card, Chip, ErrorNote } from './ui'

type PaymentLinkRow = {
  id: string; createdAt: string; status: string; amount: number; currency: string
  shortUrl: string | null; errorCode: string | null
}

const linkTone = (s: string): Tone =>
  ({ paid: 'ok', created: 'info', error: 'bad', expired: 'neutral', cancelled: 'neutral' } as Record<string, Tone>)[s] ?? 'neutral'

export default function PatientPaymentCard({ claimId, balance, paid }: { claimId: number; balance: number | null; paid: number }) {
  const qc = useQueryClient()
  const [note, setNote] = useState<string | null>(null)
  const [copied, setCopied] = useState<string | null>(null)

  // While a link is open, look again every 5 seconds so a payment shows up without a refresh.
  const links = useQuery({
    queryKey: ['payment-links', claimId],
    queryFn: () => api<PaymentLinkRow[]>(`/api/payments/claims/${claimId}`),
    refetchInterval: q => (q.state.data?.some(l => l.status === 'created') ? 5000 : false),
  })
  const receipts = useQuery({
    queryKey: ['receipts', claimId],
    queryFn: () => api<ReceiptRow[]>(`/api/payments/claims/${claimId}/receipts`),
  })

  // An open link that closes is most likely a payment: clear the old message and reload the numbers.
  const openCount = links.data?.filter(l => l.status === 'created').length ?? 0
  const prevOpen = useRef(openCount)
  useEffect(() => {
    if (openCount < prevOpen.current) {
      setNote(null)
      void qc.invalidateQueries({ queryKey: ['claim'] })
      void qc.invalidateQueries({ queryKey: ['receipts', claimId] })
      void qc.invalidateQueries({ queryKey: ['summary'] })
      void qc.invalidateQueries({ queryKey: ['collections'] })
    }
    prevOpen.current = openCount
  }, [openCount, qc, claimId])

  const create = useMutation({
    mutationFn: () => apiPost<{ shortUrl: string; reused: boolean }>('/api/payments/links', { claimId }),
    onMutate: () => setNote(null),
    onSuccess: r => {
      setNote(r.reused
        ? 'An open link for this balance already exists.'
        : 'Link created. The patient is messaged if they are opted in.')
      void qc.invalidateQueries({ queryKey: ['payment-links', claimId] })
    },
  })

  function copy(l: PaymentLinkRow) {
    if (!l.shortUrl) return
    void navigator.clipboard.writeText(l.shortUrl).then(() => setCopied(l.id))
  }

  if (balance === null && paid <= 0) return null      // nothing owed and nothing paid: no card

  const err = create.error as ApiError | null
  return (
    <Card title="Patient payment">
      <p className="text-sm">
        Balance due: <strong className="tabular-nums">{balance === null ? 'n/a' : formatMoney(balance)}</strong>
        <span className="text-muted"> · Paid by patient: {formatMoney(paid)}</span>
      </p>

      {balance !== null && balance > 0 && (
        <div className="mt-3">
          <Button disabled={create.isPending} onClick={() => create.mutate()}>
            {create.isPending ? 'Creating…' : 'Send payment link'}
          </Button>
        </div>
      )}
      {balance === 0 && <p className="mt-3 text-sm text-ok">Paid in full.</p>}

      {note && <p className="mt-3 text-sm" role="status">{note}</p>}
      {err && <div className="mt-3"><ErrorNote message={err.message} /></div>}

      {links.data && links.data.length > 0 && (
        <ul className="mt-4 space-y-2 text-sm">
          {links.data.map(l => (
            <li key={l.id} className="flex flex-wrap items-center gap-2">
              <span className="text-muted">{formatDateTime(l.createdAt)}</span>
              <span className="tabular-nums">{formatMoneyIn(l.amount, l.currency)}</span>
              <Chip tone={linkTone(l.status)}>{l.status}</Chip>
              {l.status === 'created' && l.shortUrl && (
                <>
                  <a className="text-brand hover:underline" href={l.shortUrl} target="_blank" rel="noreferrer">Open</a>
                  <button type="button" className="text-brand hover:underline" onClick={() => copy(l)}>
                    {copied === l.id ? 'Copied' : 'Copy link'}
                  </button>
                </>
              )}
            </li>
          ))}
        </ul>
      )}

      {receipts.data && receipts.data.length > 0 && (
        <div className="mt-4">
          <p className="text-label text-muted">Receipts</p>
          <ul className="mt-1 space-y-1 text-sm">
            {receipts.data.map(r => (
              <li key={r.paymentId} className="flex flex-wrap items-center gap-2">
                <span className="font-mono">{r.receiptNumber}</span>
                <span className="tabular-nums">{formatMoneyIn(r.amount, r.currency)}</span>
                <span className="text-muted">{formatDateTime(r.paidAt)}</span>
                <a className="text-brand hover:underline" target="_blank" rel="noreferrer"
                  href={`/receipt/${r.paymentId}?sig=${r.sig}`}>Open receipt</a>
              </li>
            ))}
          </ul>
        </div>
      )}
    </Card>
  )
}
