import { useRef, useState } from 'react'
import { Link } from 'react-router'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { ApiError, apiUpload } from '../lib/api'
import type { UploadResult } from '../lib/types'
import { Button, ErrorNote } from './ui'

export default function UploadBox() {
  const input = useRef<HTMLInputElement>(null)
  const [over, setOver] = useState(false)
  const qc = useQueryClient()
  const upload = useMutation({
    mutationFn: (file: File) => apiUpload<UploadResult>('/api/documents', file),
    onSuccess: () => {
      for (const key of ['documents', 'claims', 'summary']) void qc.invalidateQueries({ queryKey: [key] })
    },
  })

  const pick = (file?: File) => { if (file) upload.mutate(file) }
  const result = upload.data
  const error = upload.error as ApiError | null

  return (
    <div className="space-y-3">
      <div
        onDragOver={e => { e.preventDefault(); setOver(true) }}
        onDragLeave={() => setOver(false)}
        onDrop={e => { e.preventDefault(); setOver(false); pick(e.dataTransfer.files[0]) }}
        className={`rounded-card border-2 border-dashed px-4 py-8 text-center ${over ? 'border-brand bg-brand-soft' : 'border-line bg-surface'}`}>
        <p className="font-medium">{upload.isPending ? 'Reading the document…' : 'Drop an EOB here'}</p>
        <p className="mt-1 text-sm text-muted">PDF, PNG or JPEG, up to 10 MB. Fake documents only.</p>
        <Button className="mt-4" disabled={upload.isPending} onClick={() => input.current?.click()}>Choose a file</Button>
        <input ref={input} type="file" accept="application/pdf,image/png,image/jpeg" hidden
          onChange={e => { pick(e.target.files?.[0]); e.target.value = '' }} />
      </div>

      {error && <ErrorNote message={error.message} />}
      {result?.status === 'Imported' && (
        <p role="status" className="rounded-lg bg-ok-soft px-4 py-3 text-sm text-ok">
          Clean document: saved as a claim. <Link className="font-medium underline" to={`/claims/${result.claimId}`}>Open the claim</Link>
        </p>
      )}
      {result?.status === 'NeedsReview' && (
        <div role="status" className="rounded-lg bg-warn-soft px-4 py-3 text-sm text-warn">
          Sent to the review queue: {result.reviewReasons.length} thing{result.reviewReasons.length === 1 ? '' : 's'} to check.{' '}
          <Link className="font-medium underline" to={`/review/${result.id}`}>Review it now</Link>
        </div>
      )}
    </div>
  )
}