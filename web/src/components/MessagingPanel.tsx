import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, apiSend, type ApiError } from '../lib/api'
import { formatDateTime, type Tone } from '../lib/format'
import type { ContactView, MessageLogRow } from '../lib/types'
import { Button, Card, Chip, ErrorNote, SkeletonRows, fieldClass } from './ui'

type Channel = 'sms' | 'whatsapp' | 'none'

const msgTone = (s: string): Tone =>
  ({ delivered: 'ok', read: 'ok', sent: 'info', queued: 'neutral', deferred: 'info', skipped: 'warn', failed: 'bad', undelivered: 'bad' } as Record<string, Tone>)[s] ?? 'neutral'

const channelLabel: Record<string, string> = { sms: 'text message', whatsapp: 'WhatsApp', none: 'no messages' }
const kindLabel = (k: string) => k.replace(/^Claim/, '').replace(/([a-z])([A-Z])/g, '$1 $2')
const hourLabel = (h: number) => `${String(h).padStart(2, '0')}:00`
const hourOrNull = (v: string) => (v.trim() === '' ? null : Number(v))

export default function MessagingPanel() {
  const qc = useQueryClient()
  const [patientId, setPatientId] = useState('')
  const [phone, setPhone] = useState('')
  const [channel, setChannel] = useState<Channel>('sms')
  const [quietStart, setQuietStart] = useState('')
  const [quietEnd, setQuietEnd] = useState('')
  const [zone, setZone] = useState('')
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
    mutationFn: () => apiSend<ContactView>('PUT', `/api/messaging/contacts/${id}`, {
      phone: phone.trim(),
      channel,
      quietStartHour: hourOrNull(quietStart),
      quietEndHour: hourOrNull(quietEnd),
      timeZone: zone.trim() || 'UTC',
    }),
    onSuccess: data => {
      setPhone('')
      qc.setQueryData(['msg-contact', id], data)
      return qc.invalidateQueries({ queryKey: ['msg-log'] })
    },
  })
  const error = (save.error ?? contact.error ?? log.error) as ApiError | null
  const saved = contact.data

  return (
    <Card title="Patient messages">
      <p className="mb-3 text-sm text-muted">Demo only: use your own number and fake data. WhatsApp needs the number to have joined the Twilio sandbox.</p>
      <form className="flex flex-col gap-2" onSubmit={e => { e.preventDefault(); save.mutate() }}>
        <div className="flex flex-wrap gap-2">
          <input type="number" min={1} aria-label="Patient id" placeholder="Patient id" className={`${fieldClass} !w-32`}
            value={patientId} onChange={e => setPatientId(e.target.value)} />
          <input type="tel" aria-label="Phone number" placeholder="+919876543210" className={`${fieldClass} min-w-0 flex-1`}
            value={phone} onChange={e => setPhone(e.target.value)} />
          <select aria-label="Channel" className={`${fieldClass} !w-48`} value={channel} onChange={e => setChannel(e.target.value as Channel)}>
            <option value="sms">Text message (SMS)</option>
            <option value="whatsapp">WhatsApp</option>
            <option value="none">No messages</option>
          </select>
          <Button type="submit" disabled={!validId || !phone.trim() || save.isPending}>{save.isPending ? 'Saving…' : 'Save'}</Button>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <span className="text-sm text-muted">Quiet hours</span>
          <input type="number" min={0} max={23} aria-label="Quiet hours start (0 to 23)" placeholder="From (0-23)" className={`${fieldClass} !w-32`}
            value={quietStart} onChange={e => setQuietStart(e.target.value)} />
          <input type="number" min={0} max={23} aria-label="Quiet hours end (0 to 23)" placeholder="To (0-23)" className={`${fieldClass} !w-32`}
            value={quietEnd} onChange={e => setQuietEnd(e.target.value)} />
          <input list="msg-zones" aria-label="Time zone" placeholder="Time zone, e.g. Asia/Kolkata" className={`${fieldClass} min-w-0 flex-1`}
            value={zone} onChange={e => setZone(e.target.value)} />
          <datalist id="msg-zones">
            <option value="Asia/Kolkata" />
            <option value="America/New_York" />
            <option value="America/Chicago" />
            <option value="America/Los_Angeles" />
            <option value="UTC" />
          </datalist>
        </div>
      </form>

      {validId && saved && saved.phoneMasked && (
        <p className="mt-3 flex flex-wrap items-center gap-2 text-sm">
          <span>
            Saved for patient {id}: {saved.phoneMasked} · {channelLabel[saved.channel] ?? saved.channel}
            {saved.quietStartHour !== null && saved.quietEndHour !== null &&
              ` · quiet ${hourLabel(saved.quietStartHour)}–${hourLabel(saved.quietEndHour)} (${saved.timeZone})`}
          </span>
          {saved.optedOut && <Chip tone="warn">Opted out (STOP)</Chip>}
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