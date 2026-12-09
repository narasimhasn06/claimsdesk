import { useQuery } from '@tanstack/react-query'
import { useParams, useSearchParams } from 'react-router'
import { api } from '../lib/api'
import { formatDateTime, formatMoneyIn } from '../lib/format'
import type { PublicReceipt } from '../lib/types'
import { Button, Card, Skeleton } from '../components/ui'

export default function ReceiptPage() {
  const { id } = useParams()
  const [params] = useSearchParams()
  const sig = params.get('sig') ?? ''
  const receipt = useQuery({
    queryKey: ['receipt', id, sig],
    queryFn: () => api<PublicReceipt>(`/api/payments/public/receipt/${id}?sig=${encodeURIComponent(sig)}`),
    retry: false,
    staleTime: Infinity,
  })
  const r = receipt.data

  return (
    <main className="mx-auto max-w-md p-6">
      <p className="mb-4 text-lg font-semibold tracking-tight">Summit Billing Partners</p>
      <Card title="Payment receipt">
        {receipt.error ? <p>This receipt link is not valid. Please ask the billing office to send it again.</p>
          : !r ? <Skeleton className="h-24 w-full" />
          : (
            <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-2 text-sm">
              <dt className="text-muted">Receipt</dt><dd className="font-mono">{r.receiptNumber}</dd>
              <dt className="text-muted">Paid on</dt><dd>{formatDateTime(r.paidAt)}</dd>
              <dt className="text-muted">For</dt><dd>Patient balance</dd>
              <dt className="text-muted">Amount</dt><dd className="text-lg font-semibold tabular-nums">{formatMoneyIn(r.amount, r.currency)}</dd>
            </dl>
          )}
      </Card>
      {r && <div className="no-print mt-4"><Button onClick={() => window.print()}>Print or save as PDF</Button></div>}
      <p className="mt-4 text-sm text-muted">ClaimsDesk demo: fake data and test payments only. This is not a tax invoice.</p>
    </main>
  )
}
