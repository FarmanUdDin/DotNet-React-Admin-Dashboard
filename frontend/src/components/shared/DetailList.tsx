import type { ReactNode } from 'react'

/** A labelled list of read-only values (customer details, order summary, …). */
export function DetailList({ items }: { items: { label: string; value: ReactNode }[] }) {
  return (
    <dl className="divide-y divide-line">
      {items.map(({ label, value }) => (
        <div key={label} className="grid grid-cols-3 gap-4 py-2.5">
          <dt className="text-ink-subtle">{label}</dt>
          <dd className="col-span-2 break-words text-ink">{value ?? '—'}</dd>
        </div>
      ))}
    </dl>
  )
}
