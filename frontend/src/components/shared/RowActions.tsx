import type { ReactNode } from 'react'
import { MoreHorizontal } from 'lucide-react'
import { Dropdown, DropdownItem } from '@/components/ui/Dropdown'

export interface RowAction {
  label: string
  icon?: ReactNode
  onSelect: () => void
  /** Hidden when false (e.g. the role cannot do it, or the API would reject it). */
  visible?: boolean
}

/** A compact, keyboard-accessible "…" menu for row-level actions. Renders nothing if no action applies. */
export function RowActions({ label, actions }: { label: string; actions: RowAction[] }) {
  const visible = actions.filter((action) => action.visible !== false)
  if (visible.length === 0) return null

  return (
    <div className="inline-flex justify-end">
      <Dropdown triggerLabel={`Actions for ${label}`} trigger={<MoreHorizontal className="size-4.5 text-ink-subtle" aria-hidden />}>
        {(close) =>
          visible.map((action) => (
            <DropdownItem
              key={action.label}
              icon={action.icon}
              onSelect={() => {
                close()
                action.onSelect()
              }}
            >
              {action.label}
            </DropdownItem>
          ))
        }
      </Dropdown>
    </div>
  )
}
