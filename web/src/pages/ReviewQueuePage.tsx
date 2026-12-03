import { useQuery } from '@tanstack/react-query'
import { Link, useSearchParams } from 'react-router'
import { api } from '../lib/api'
import { formatDateTime } from '../lib/format'
import type { DocRow } from '../lib/types'
import { Card, Chip, EmptyState, ErrorNote, PageHeader, SkeletonRows, StatusChip } from '../components/ui'
import UploadBox from '../components/UploadBox'

const tabs = [
  { value: 'NeedsReview', label: 'Needs review' },
  { value: 'Imported', label: 'Imported' },
  { value: '', label: 'All' },
]

export default function ReviewQueuePage() {
  const [params, setParams] = useSearchParams()
  const status = params.get('status') ?? 'NeedsReview'
  const docs = useQuery({
    queryKey: ['documents', status],
    queryFn: () => api<DocRow[]>(`/api/documents${status ? `?status=${status}` : ''}`),
  })
  const tab = (active: boolean) =>
    `rounded-full border px-3 py-1 text-sm ${active ? 'border-brand bg-brand text-on-brand' : 'border-line bg-surface hover:bg-sunken'}`

  return (
    <section className="space-y-5">
      <PageHeader title="Review queue" subtitle="Documents the checks could not approve on their own" />
      <UploadBox />

      <div className="flex flex-wrap gap-2" role="group" aria-label="Filter documents">
        {tabs.map(t => (
          <button key={t.value} className={tab(status === t.value)} onClick={() => setParams(t.value === 'NeedsReview' ? {} : { status: t.value }, { replace: true })}>{t.label}</button>
        ))}
      </div>

      {docs.error && <ErrorNote message={(docs.error as Error).message} />}
      {docs.isLoading && <SkeletonRows rows={4} />}
      {docs.data?.length === 0 && (
        <EmptyState title={status === 'NeedsReview' ? 'Nothing waiting for review' : 'No documents yet'}
          hint="Upload an EOB above. Clean documents become claims automatically; doubtful ones appear here." />
      )}

      <ul className="space-y-3">
        {docs.data?.map(d => (
          <li key={d.id}>
            <Card className="hover:bg-sunken">
              <Link to={d.status === 'Imported' && d.claimId ? `/claims/${d.claimId}` : `/review/${d.id}`} className="block">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <span className="font-medium break-all">{d.originalFileName}</span>
                  <StatusChip status={d.status} />
                </div>
                <p className="mt-1 text-sm text-muted">{d.uploadedBy} · {formatDateTime(d.uploadedAt)}</p>
                {d.reviewReasons.length > 0 && (
                  <div className="mt-2 flex flex-wrap gap-2">
                    {d.reviewReasons.slice(0, 3).map(r => <Chip key={r} tone="warn">{r}</Chip>)}
                    {d.reviewReasons.length > 3 && <Chip>+{d.reviewReasons.length - 3} more</Chip>}
                  </div>
                )}
              </Link>
            </Card>
          </li>
        ))}
      </ul>
    </section>
  )
}