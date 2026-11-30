import { useEffect, useId, useRef, useState, type ReactNode } from 'react'
import { cn } from '@/utils/cn'

interface DropdownProps {
  /** Renders the trigger button's content. */
  trigger: ReactNode
  triggerLabel: string
  children: (close: () => void) => ReactNode
  align?: 'left' | 'right'
}

/**
 * Accessible menu button: Enter/Space/ArrowDown open it, Escape and outside clicks close it,
 * ArrowUp/ArrowDown move between items, and focus returns to the trigger on close.
 */
export function Dropdown({ trigger, triggerLabel, children, align = 'right' }: DropdownProps) {
  const [open, setOpen] = useState(false)
  const menuId = useId()
  const rootRef = useRef<HTMLDivElement>(null)
  const triggerRef = useRef<HTMLButtonElement>(null)
  const wasOpen = useRef(false)

  const close = () => setOpen(false)

  useEffect(() => {
    if (!open) {
      // Return focus to the trigger after the menu closes (not on first render).
      if (wasOpen.current) {
        wasOpen.current = false
        if (rootRef.current?.contains(document.activeElement) || document.activeElement === document.body) {
          triggerRef.current?.focus()
        }
      }
      return
    }

    wasOpen.current = true

    const items = () => Array.from(rootRef.current?.querySelectorAll<HTMLElement>('[role="menuitem"]') ?? [])
    items()[0]?.focus()

    const onPointerDown = (event: PointerEvent) => {
      if (!rootRef.current?.contains(event.target as Node)) {
        setOpen(false)
      }
    }

    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        setOpen(false)
      } else if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
        event.preventDefault()
        const list = items()
        const index = list.indexOf(document.activeElement as HTMLElement)
        const next = event.key === 'ArrowDown' ? (index + 1) % list.length : (index - 1 + list.length) % list.length
        list[next]?.focus()
      }
    }

    document.addEventListener('pointerdown', onPointerDown)
    document.addEventListener('keydown', onKeyDown)
    return () => {
      document.removeEventListener('pointerdown', onPointerDown)
      document.removeEventListener('keydown', onKeyDown)
    }
  }, [open])

  return (
    <div ref={rootRef} className="relative">
      <button
        ref={triggerRef}
        type="button"
        aria-label={triggerLabel}
        aria-haspopup="menu"
        aria-expanded={open}
        aria-controls={open ? menuId : undefined}
        onClick={() => setOpen((value) => !value)}
        onKeyDown={(event) => {
          if (event.key === 'ArrowDown') {
            event.preventDefault()
            setOpen(true)
          }
        }}
        className="flex items-center gap-2 rounded-control p-1 hover:bg-surface-muted"
      >
        {trigger}
      </button>
      {open && (
        <div
          id={menuId}
          role="menu"
          className={cn(
            'absolute z-40 mt-2 w-60 overflow-hidden rounded-card border border-line bg-surface py-1 shadow-popover',
            align === 'right' ? 'right-0' : 'left-0',
          )}
        >
          {children(close)}
        </div>
      )}
    </div>
  )
}

export function DropdownItem({ icon, children, onSelect }: { icon?: ReactNode; children: ReactNode; onSelect: () => void }) {
  return (
    <button
      type="button"
      role="menuitem"
      tabIndex={-1}
      onClick={onSelect}
      className="flex w-full items-center gap-2.5 px-3 py-2 text-left text-sm text-ink hover:bg-surface-muted focus:bg-surface-muted focus:outline-none"
    >
      {icon}
      {children}
    </button>
  )
}
