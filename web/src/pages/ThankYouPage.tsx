import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { useSearchParams } from 'react-router'
import { api } from '../lib/api'
import { formatMoneyIn } from '../lib/format'
import type { PaymentStatus } from '../lib/types'
import { Card, Skeleton } from '../components/ui'

const MAX_CHECKS = 20          // 20 checks, 2 seconds apart: about 40 seconds for the bank's confirmation to arrive

export default function ThankYouPage() {
  const [params] = useSearchParams()
  // Razorpay adds this to the address when it sends the patient back.
  const reference = params.get('razorpay_payment_link_reference_id') ?? ''

  const [checks, setChecks] = useState(0)
  const status = useQuery({
    queryKey: ['pay-status', reference],
    queryFn: () => {
      setChecks(n => n + 1)
      return api<PaymentStatus>(`/api/payments/public/status?reference=${encodeURIComponent(reference)}`)
    },
    enabled: reference.length > 0,
    retry: false,
    refetchInterval: q => (q.state.data?.status === 'created' && checks < MAX_CHECKS ? 2000 : false),
  })
  const s = status.data

  let body: React.ReactNode
  if (!reference) {
    body = <p>This page needs a payment reference. Please use the link from your payment message.</p>
  } else if (status.error) {
    body = <p>We could not find this payment. If money left your account, please contact the billing office.</p>
  } else if (!s) {
    body = <Skeleton className="h-16 w-full" />
  } else if (s.status === 'paid') {
    body = (
      <>
        <h1 className="text-xl font-semibold">Thank you, your payment was received</h1>
        <p className="mt-2 tabular-nums">{formatMoneyIn(s.amount, s.currency)}</p>
        {s.paymentId && s.sig && (
          <p className="mt-4"><a className="text-brand hover:underline" href={`/receipt/${s.paymentId}?sig=${s.sig}`}>View your receipt</a></p>
        )}
      </>
    )
  } else if (s.status === 'created') {
    body = checks >= MAX_CHECKS
      ? <p>We have not had the confirmation yet. This can take a minute. Refresh this page to check again, and please do not pay a second time.</p>
      : <p>Confirming your payment with the bank. Please keep this page open.</p>
  } else {
    body = <p>This payment link is no longer active. Please contact the billing office.</p>
  }

  return (
    <main className="mx-auto max-w-md p-6">
      <p className="mb-4 text-lg font-semibold tracking-tight">Summit Billing Partners</p>
      <Card><div role="status">{body}</div></Card>
      <p className="mt-4 text-sm text-muted">ClaimsDesk demo: fake data and test payments only.</p>
    </main>
  )
}
