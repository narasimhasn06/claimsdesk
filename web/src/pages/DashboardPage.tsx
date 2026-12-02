import { useQuery } from '@tanstack/react-query'
import { api } from '../lib/api'

type ClaimRow = { id: number; claimNumber: string; status: string; dateOfService: string; billedAmount: number; payer: string }
type ClaimPage = { total: number; items: ClaimRow[] }

export default function DashboardPage() {
  const { data, isLoading, error } = useQuery({
    queryKey: ['claims', 'latest'],
    queryFn: () => api<ClaimPage>('/api/claims?pageSize=5'),
  })

  return (
    <section className="space-y-4">
      <h1 className="text-2xl font-semibold">Dashboard</h1>
      <div className="rounded-2xl border border-slate-200 bg-white p-4 dark:border-slate-800 dark:bg-slate-900">
        <p className="text-sm text-slate-500">Claims in the system</p>
        <p className="text-3xl font-semibold">{isLoading ? '…' : data?.total}</p>
      </div>
      {error && <p className="text-red-600">{(error as Error).message}</p>}
      <ul className="divide-y divide-slate-200 rounded-2xl border border-slate-200 bg-white px-4 dark:divide-slate-800 dark:border-slate-800 dark:bg-slate-900">
        {data?.items.map(c => (
          <li key={c.id} className="flex justify-between gap-4 py-3 text-sm">
            <span>{c.claimNumber} · {c.payer}</span>
            <span className="text-slate-500">{c.status}</span>
          </li>
        ))}
      </ul>
    </section>
  )
}