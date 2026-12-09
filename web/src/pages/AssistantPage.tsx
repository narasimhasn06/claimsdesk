import { useEffect, useRef, useState, type FormEvent, type KeyboardEvent } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, apiDelete, apiPost } from '../lib/api'
import type { AskResponse, AssistantMessage, AssistantUsage, Conversation, ConversationRow } from '../lib/types'
import { Button, Card, Chip, ErrorNote, PageHeader, fieldClass } from '../components/ui'
import AssistantAnswer from '../components/AssistantAnswer'

const MAX_CHARS = 500          // the same limit the server enforces (Assistant:MaxQuestionChars)

function Reply({ message }: { message: AssistantMessage }) {
  return (
    <div className="max-w-[90%] rounded-2xl rounded-bl-sm border border-line bg-sunken px-4 py-3">
      {message.outcome === 'Refused' && <div className="mb-2"><Chip>Off topic</Chip></div>}
      {message.outcome === 'Unverified' && <div className="mb-2"><Chip tone="warn">Not verified</Chip></div>}
      <AssistantAnswer text={message.text} citations={message.citations} />
    </div>
  )
}

export default function AssistantPage() {
  const qc = useQueryClient()
  const [conversationId, setConversationId] = useState<string | null>(null)
  const [messages, setMessages] = useState<AssistantMessage[]>([])
  const [draft, setDraft] = useState('')
  const [error, setError] = useState<string | null>(null)
  const endRef = useRef<HTMLDivElement>(null)

  const usage = useQuery({ queryKey: ['assistant-usage'], queryFn: () => api<AssistantUsage>('/api/assistant/usage') })
  const suggestions = useQuery({
    queryKey: ['assistant-suggestions'],
    queryFn: () => api<string[]>('/api/assistant/suggestions'),
    staleTime: Infinity,
  })
  const historyKept = usage.data?.historyKept ?? false          // false for the shared demo account
  const conversations = useQuery({
    queryKey: ['assistant-conversations'],
    queryFn: () => api<ConversationRow[]>('/api/assistant/conversations'),
    enabled: historyKept,
  })

  const ask = useMutation({
    mutationFn: (question: string) =>
      apiPost<AskResponse>('/api/assistant/ask', { question, conversationId }),
    onMutate: question => {
      setError(null)
      setDraft('')
      setMessages(m => [...m, { role: 'user', text: question, outcome: null, citations: [], at: new Date().toISOString() }])
    },
    onSuccess: r => {
      setConversationId(r.conversationId)
      setMessages(m => [...m, { role: 'assistant', text: r.answer, outcome: r.outcome, citations: r.citations, at: new Date().toISOString() }])
      void qc.invalidateQueries({ queryKey: ['assistant-conversations'] })
      void qc.invalidateQueries({ queryKey: ['assistant-usage'] })
    },
    onError: (e, question) => {
      setMessages(m => m.slice(0, -1))        // take the unanswered question back out of the list...
      setDraft(question)                       // ...and put it back in the box, ready to try again
      setError(e instanceof Error ? e.message : 'The assistant could not be reached.')
    },
  })

  useEffect(() => {
    endRef.current?.scrollIntoView({ behavior: 'smooth', block: 'end' })
  }, [messages, ask.isPending])

  const u = usage.data
  const left = u ? Math.max(0, u.limitToday - u.usedToday) : null
  const blocked = ask.isPending || left === 0

  function send(text: string) {
    const q = text.trim()
    if (!q || q.length > MAX_CHARS || blocked) return
    ask.mutate(q)
  }
  const onSubmit = (e: FormEvent) => { e.preventDefault(); send(draft) }
  const onKey = (e: KeyboardEvent<HTMLTextAreaElement>) => {
    if (e.key === 'Enter' && !e.shiftKey && !e.nativeEvent.isComposing) { e.preventDefault(); send(draft) }
  }

  function startNew() {
    setConversationId(null)
    setMessages([])
    setError(null)
  }

  async function open(id: string) {
    setError(null)
    try {
      const c = await api<Conversation>(`/api/assistant/conversations/${id}`)
      setConversationId(c.id)
      setMessages(c.messages)
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Could not open that chat.')
    }
  }

  async function remove(c: ConversationRow) {
    if (!window.confirm(`Delete the chat "${c.title}"? This cannot be undone.`)) return
    try {
      await apiDelete(`/api/assistant/conversations/${c.id}`)
      if (c.id === conversationId) startNew()
      void qc.invalidateQueries({ queryKey: ['assistant-conversations'] })
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Could not delete that chat.')
    }
  }

  return (
    <>
      <PageHeader
        title="Assistant"
        subtitle="Ask about claims, denials, payers, balances and collections. It can only read."
        actions={<Button variant="quiet" onClick={startNew} disabled={ask.isPending || messages.length === 0}>New chat</Button>}
      />
      <div className={`grid gap-4 ${historyKept ? 'lg:grid-cols-[16rem_minmax(0,1fr)]' : ''}`}>
        {historyKept && (
          <Card title="Recent chats" className="h-fit">
            {conversations.data && conversations.data.length > 0 ? (
              <ul className="space-y-1">
                {conversations.data.map(c => (
                  <li key={c.id} className="flex items-center gap-1">
                    <button
                      onClick={() => void open(c.id)}
                      title={c.title}
                      className={`min-w-0 flex-1 truncate rounded-lg px-2 py-1.5 text-left text-sm hover:bg-sunken ${c.id === conversationId ? 'bg-sunken font-medium' : ''}`}>
                      {c.title}
                    </button>
                    <button
                      onClick={() => void remove(c)}
                      aria-label={`Delete the chat ${c.title}`}
                      className="rounded-lg px-2 py-1 text-muted hover:bg-sunken hover:text-bad">
                      ×
                    </button>
                  </li>
                ))}
              </ul>
            ) : (
              <p className="text-sm text-muted">{conversations.isLoading ? 'Loading…' : 'No chats yet.'}</p>
            )}
          </Card>
        )}

        <Card className="flex min-h-[60vh] flex-col">
          <div className="flex-1 space-y-4" aria-live="polite">
            {messages.length === 0 && (
              <div>
                <p className="mb-3 text-sm text-muted">Try one of these:</p>
                <div className="flex flex-wrap gap-2">
                  {(suggestions.data ?? []).map(s => (
                    <button key={s} onClick={() => send(s)} disabled={blocked}
                      className="rounded-full border border-line px-3 py-1.5 text-left text-sm hover:bg-sunken disabled:opacity-50">
                      {s}
                    </button>
                  ))}
                </div>
              </div>
            )}
            {messages.map((m, i) => m.role === 'user'
              ? <div key={i} className="ml-auto w-fit max-w-[85%] whitespace-pre-wrap rounded-2xl rounded-br-sm bg-brand px-4 py-2 text-sm text-on-brand">{m.text}</div>
              : <Reply key={i} message={m} />)}
            {ask.isPending && <p className="text-sm text-muted" role="status">Looking it up…</p>}
            <div ref={endRef} />
          </div>

          {error && <div className="mt-3"><ErrorNote message={error} /></div>}

          <form onSubmit={onSubmit} className="mt-4 border-t border-line pt-3">
            <label htmlFor="assistant-question" className="sr-only">Your question</label>
            <textarea
              id="assistant-question"
              rows={2}
              value={draft}
              maxLength={MAX_CHARS}
              onChange={e => setDraft(e.target.value)}
              onKeyDown={onKey}
              disabled={left === 0}
              placeholder="Ask about your claims (Enter to send, Shift+Enter for a new line)"
              className={`${fieldClass} resize-none`}
            />
            <div className="mt-2 flex flex-wrap items-center justify-between gap-2 text-xs text-muted">
              <span>
                {draft.length}/{MAX_CHARS}
                {u && left != null && ` · ${left} of ${u.limitToday} questions left today`}
              </span>
              <Button type="submit" disabled={!draft.trim() || blocked}>Ask</Button>
            </div>
            <p className="mt-2 text-xs text-muted">
              Answers come only from the claims data and can still be wrong, so open the linked claim before you act.
              Don't type patient names or other personal details.
              {!historyKept && u && ' On the shared demo account, chats are not listed and are cleared after a day.'}
            </p>
          </form>
        </Card>
      </div>
    </>
  )
}
