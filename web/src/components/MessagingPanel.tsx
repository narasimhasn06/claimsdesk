import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, apiSend, type ApiError } from '../lib/api'
import { formatDateTime, type Tone } from '../lib/format'
import type { ContactView, MessageLogRow } from '../lib/types'
import { Button, Card, Chip, ErrorNote, SkeletonRows, fieldClass } from './ui'

const msgTone = (s: string): Tone =>
  ({ delivered: 'ok', read: 'ok', sent: 'info', queued: 'neutral', skipped: 'warn', failed: 'bad', undelivered: 'bad' } as Record<string, Tone>)[s] ?? 'neutral'

const kindLabel = (k: string) => k.replace(/^Claim/, '').replace(/([a-z])([A-Z])/g, '$1 $2')

export default function MessagingPanel() {
  const qc = useQueryClient()
  const [patientId, setPatientId] = useState('')
  const [phone, setPhone] = useState('')
  const [channel, setChannel] = useState<'sms' | 'none'>('sms')
  const id = Number(patientId)
  const validId = Number.isInteger(id) && id > 0

  const contact = useQuery({
    queryKey: ['msg-contact', id],
    queryFn: () => api<ContactView>(`/api/messaging/contacts/${id}`),
    enabled: validId,
  })
  const log = useQuery({
    queryKey: ['msg-log'],
    queryFn: () => api<MessageLogRow[]>('/api/messaging/log'),
    refetchInterval: 15_000,
  })
  const save = useMutation({
    mutationFn: () => apiSend<ContactView>('PUT', `/api/messaging/contacts/${id}`, { phone: phone.trim(), channel }),
    onSuccess: data => {
      setPhone('')
      qc.setQueryData(['msg-contact', id], data)
      return qc.invalidateQueries({ queryKey: ['msg-log'] })
    },
  })
  const error = (save.error ?? contact.error ?? log.error) as ApiError | null

  return (
    <Card title="Patient text messages">
      <p className="mb-3 text-sm text-muted">Demo only: use your own verified number and fake data.</p>
      <form className="flex flex-wrap gap-2" onSubmit={e => { e.preventDefault(); save.mutate() }}>
        <input type="number" min={1} aria-label="Patient id" placeholder="Patient id" className={`${fieldClass} !w-32`}
          value={patientId} onChange={e => setPatientId(e.target.value)} />
        <input type="tel" aria-label="Phone number" placeholder="+919876543210" className={`${fieldClass} min-w-0 flex-1`}
          value={phone} onChange={e => setPhone(e.target.value)} />
        <select aria-label="Channel" className={`${fieldClass} !w-48`} value={channel} onChange={e => setChannel(e.target.value as 'sms' | 'none')}>
          <option value="sms">Text message (SMS)</option>
          <option value="none">No messages</option>
        </select>
        <Button type="submit" disabled={!validId || !phone.trim() || save.isPending}>{save.isPending ? 'Saving…' : 'Save'}</Button>
      </form>

      {validId && contact.data && contact.data.phoneMasked && (
        <p className="mt-3 flex flex-wrap items-center gap-2 text-sm">
          <span>Saved for patient {id}: {contact.data.phoneMasked} · {contact.data.channel}</span>
          {contact.data.optedOut && <Chip tone="warn">Opted out (STOP)</Chip>}
        </p>
      )}
      {save.isSuccess && <p role="status" className="mt-2 text-sm text-ok">Saved.</p>}
      {error && <div className="mt-3"><ErrorNote message={error.message} details={error.details} /></div>}

      <h3 className="mb-1 mt-5 text-sm font-semibold">Recent messages</h3>
      {log.isLoading && <SkeletonRows rows={3} />}
      {log.data?.length === 0 && <p className="text-sm text-muted">No messages yet.</p>}
      <ul className="divide-y divide-line">
        {log.data?.map(m => (
          <li key={m.id} className="flex flex-wrap items-center justify-between gap-2 py-2 text-sm">
            <span className="min-w-0 text-muted">
              {formatDateTime(m.at)} · {kindLabel(m.kind)} · claim {m.claimId} · {m.channel}{m.errorCode ? ` · ${m.errorCode}` : ''}
            </span>
            <Chip tone={msgTone(m.status)}>{m.status}</Chip>
          </li>
        ))}
      </ul>
    </Card>
  )
}