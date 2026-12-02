export default function ComingSoon({ title, day }: { title: string; day: number }) {
  return (
    <section>
      <h1 className="text-2xl font-semibold">{title}</h1>
      <p className="mt-2 text-slate-500">Arrives on Day {day}.</p>
    </section>
  )
}
