import { Fragment, type ReactNode } from 'react'
import { Link } from 'react-router'
import type { CitedClaim } from '../lib/types'

// The model writes light markdown: **bold**, "* " or "- " bullets and plain lines. We render only that,
// as React elements (never as HTML), and turn each cited claim number into a link to its claim.
const TOKEN = /(\*\*[^*]+\*\*|CLM-\d{4}-\d{5})/g

function inline(text: string, cited: Map<string, number>): ReactNode[] {
  return text.split(TOKEN).filter(Boolean).map((part, i) => {
    if (part.length > 4 && part.startsWith('**') && part.endsWith('**'))
      return <strong key={i}>{inline(part.slice(2, -2), cited)}</strong>
    const id = cited.get(part.toUpperCase())
    if (id != null)
      return <Link key={i} to={`/claims/${id}`} className="whitespace-nowrap font-mono text-brand hover:underline">{part}</Link>
    return <Fragment key={i}>{part}</Fragment>
  })
}

export default function AssistantAnswer({ text, citations }: { text: string; citations: CitedClaim[] }) {
  const cited = new Map(citations.map(c => [c.claimNumber.toUpperCase(), c.claimId]))
  const blocks: ReactNode[] = []
  let items: string[] = []
  const flush = () => {
    if (items.length > 0)
      blocks.push(
        <ul key={`list-${blocks.length}`} className="ml-5 list-disc space-y-1">
          {items.map((t, i) => <li key={i}>{inline(t, cited)}</li>)}
        </ul>)
    items = []
  }

  for (const raw of text.split('\n')) {
    const line = raw.trim()
    const bullet = /^[*-]\s+(.*)$/.exec(line)
    if (bullet) { items.push(bullet[1]); continue }
    flush()
    if (line) blocks.push(<p key={`p-${blocks.length}`}>{inline(line, cited)}</p>)
  }
  flush()

  return <div className="space-y-2 text-sm leading-relaxed">{blocks}</div>
}
