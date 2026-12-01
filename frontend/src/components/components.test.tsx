import { describe, expect, it, vi } from 'vitest'
import { act, fireEvent, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { DataTable, type Column } from '@/components/shared/DataTable'
import { OrderStatusBadge } from '@/components/shared/OrderStatusBadge'
import { ConfirmDialog, Dialog } from '@/components/ui/Dialog'
import { EmptyState, ErrorState } from '@/components/ui/Feedback'
import { Pagination } from '@/components/ui/Pagination'
import { ToastProvider } from '@/components/ui/Toast'
import { useToast } from '@/components/ui/toast-context'
import { ApiError } from '@/services/api/api-error'
import type { OrderStatus, PagedResult } from '@/types/api'

interface Row {
  id: string
  name: string
  price: number
}

const columns: Column<Row>[] = [
  { id: 'name', header: 'Name', cell: (row) => row.name, sortKey: 'name' },
  { id: 'price', header: 'Price', cell: (row) => row.price.toFixed(2), sortKey: 'price', hideOnMobile: true },
]

function pageOf(items: Row[], totalCount = items.length, page = 1): PagedResult<Row> {
  const pageSize = 10
  const totalPages = Math.ceil(totalCount / pageSize)
  return { items, page, pageSize, totalCount, totalPages, hasPreviousPage: page > 1, hasNextPage: page < totalPages }
}

function query(overrides: Partial<Parameters<typeof DataTable<Row>>[0]['query']> = {}) {
  return { data: undefined, isPending: false, isError: false, error: null, isFetching: false, isPlaceholderData: false, refetch: vi.fn(), ...overrides }
}

describe('DataTable', () => {
  const baseProps = {
    columns,
    rowKey: (row: Row) => row.id,
    onPageChange: vi.fn(),
    empty: { title: 'No products yet', description: 'Create your first product.' },
    caption: 'Products',
  }

  it('shows a labelled loading skeleton while pending', () => {
    render(<DataTable {...baseProps} query={query({ isPending: true })} />)

    expect(screen.getByLabelText('Loading Products')).toHaveAttribute('aria-busy', 'true')
    expect(screen.queryByRole('table')).not.toBeInTheDocument()
  })

  it('shows the API error with a working retry', async () => {
    const user = userEvent.setup()
    const refetch = vi.fn()
    const error = new ApiError({ kind: 'server', status: 500, message: 'Something went wrong on the server. Please try again later.' })

    render(<DataTable {...baseProps} query={query({ isError: true, error, refetch })} />)

    expect(screen.getByText(/something went wrong on the server/i)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /try again/i }))
    expect(refetch).toHaveBeenCalledTimes(1)
  })

  it('shows the empty state when the API returns no rows', () => {
    render(<DataTable {...baseProps} query={query({ data: pageOf([]) })} />)

    expect(screen.getByText('No products yet')).toBeInTheDocument()
    expect(screen.getByText('Create your first product.')).toBeInTheDocument()
  })

  it('renders rows, a caption, sort state and row actions', async () => {
    const user = userEvent.setup()
    const onToggle = vi.fn()
    const rows = [
      { id: '1', name: 'Mouse', price: 24.99 },
      { id: '2', name: 'Dock', price: 189 },
    ]

    render(
      <DataTable
        {...baseProps}
        query={query({ data: pageOf(rows) })}
        sort={{ sortBy: 'price', sortDirection: 'desc', onToggle }}
        rowActions={(row) => <button type="button">Edit {row.name}</button>}
      />,
    )

    const table = screen.getByRole('table', { name: 'Products' })
    expect(within(table).getAllByRole('row')).toHaveLength(3)
    expect(within(table).getByText('189.00')).toBeInTheDocument()
    expect(within(table).getByRole('columnheader', { name: /price/i })).toHaveAttribute('aria-sort', 'descending')
    expect(within(table).getByRole('columnheader', { name: /name/i })).not.toHaveAttribute('aria-sort')
    expect(within(table).getByRole('button', { name: 'Edit Dock' })).toBeInTheDocument()

    await user.click(within(table).getByRole('button', { name: /^name/i }))
    expect(onToggle).toHaveBeenCalledWith('name')
  })

  it('dims stale rows and disables paging while a new page loads', () => {
    render(<DataTable {...baseProps} query={query({ data: pageOf([{ id: '1', name: 'Mouse', price: 1 }], 25), isFetching: true, isPlaceholderData: true })} />)

    expect(screen.getByRole('button', { name: 'Next page' })).toBeDisabled()
    expect(screen.getByRole('table').parentElement?.parentElement).toHaveAttribute('aria-busy', 'true')
  })
})

describe('Pagination', () => {
  it('reports the visible range and moves between pages', async () => {
    const user = userEvent.setup()
    const onPageChange = vi.fn()

    render(<Pagination page={2} pageSize={10} totalCount={25} totalPages={3} onPageChange={onPageChange} />)

    expect(screen.getByRole('navigation', { name: 'Pagination' })).toHaveTextContent('Showing 11–20 of 25')
    expect(screen.getByText('Page 2 of 3')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Previous page' }))
    await user.click(screen.getByRole('button', { name: 'Next page' }))
    expect(onPageChange.mock.calls).toEqual([[1], [3]])
  })

  it('disables the buttons at the edges and shows a partial last page', () => {
    const { rerender } = render(<Pagination page={1} pageSize={10} totalCount={25} totalPages={3} onPageChange={vi.fn()} />)
    expect(screen.getByRole('button', { name: 'Previous page' })).toBeDisabled()

    rerender(<Pagination page={3} pageSize={10} totalCount={25} totalPages={3} onPageChange={vi.fn()} />)
    expect(screen.getByRole('button', { name: 'Next page' })).toBeDisabled()
    expect(screen.getByRole('navigation')).toHaveTextContent('Showing 21–25 of 25')
  })

  it('renders nothing when there are no results', () => {
    const { container } = render(<Pagination page={1} pageSize={10} totalCount={0} totalPages={0} onPageChange={vi.fn()} />)

    expect(container).toBeEmptyDOMElement()
  })
})

describe('Dialog and ConfirmDialog', () => {
  function Harness({ busy = false }: { busy?: boolean }) {
    const [open, setOpen] = useState(false)
    return (
      <>
        <button type="button" onClick={() => setOpen(true)}>
          Open dialog
        </button>
        <Dialog open={open} onClose={() => setOpen(false)} title="Edit product" description="Change the details." busy={busy}>
          <input aria-label="First field" />
          <button type="button">Last button</button>
        </Dialog>
      </>
    )
  }

  it('is a labelled modal that traps focus, closes on Escape and restores focus', async () => {
    const user = userEvent.setup()
    render(<Harness />)
    const opener = screen.getByRole('button', { name: 'Open dialog' })

    await user.click(opener)
    const dialog = screen.getByRole('dialog', { name: 'Edit product' })
    expect(dialog).toHaveAttribute('aria-modal', 'true')
    expect(dialog).toHaveAccessibleDescription('Change the details.')

    // Focus starts inside and Tab wraps around instead of leaving the dialog.
    expect(dialog).toContainElement(document.activeElement as HTMLElement)
    for (let i = 0; i < 5; i++) {
      await user.tab()
      expect(dialog).toContainElement(document.activeElement as HTMLElement)
    }

    await user.keyboard('{Escape}')
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(opener).toHaveFocus()
  })

  it('cannot be dismissed with Escape while busy', async () => {
    const user = userEvent.setup()
    render(<Harness busy />)

    await user.click(screen.getByRole('button', { name: 'Open dialog' }))
    await user.keyboard('{Escape}')

    expect(screen.getByRole('dialog')).toBeInTheDocument()
  })

  it('confirms or cancels without side effects until confirmed', async () => {
    const user = userEvent.setup()
    const onConfirm = vi.fn()
    const onClose = vi.fn()

    render(<ConfirmDialog open onClose={onClose} onConfirm={onConfirm} title="Delete customer?" message="This cannot be undone." confirmLabel="Delete permanently" />)

    const dialog = screen.getByRole('dialog', { name: 'Delete customer?' })
    expect(dialog).toHaveTextContent('This cannot be undone.')
    // The confirm button gets initial focus for keyboard users.
    expect(within(dialog).getByRole('button', { name: 'Delete permanently' })).toHaveFocus()

    await user.click(within(dialog).getByRole('button', { name: 'Cancel' }))
    expect(onClose).toHaveBeenCalledTimes(1)
    expect(onConfirm).not.toHaveBeenCalled()

    await user.click(within(dialog).getByRole('button', { name: 'Delete permanently' }))
    expect(onConfirm).toHaveBeenCalledTimes(1)
  })

  it('disables both buttons while the action is pending', () => {
    render(<ConfirmDialog open onClose={vi.fn()} onConfirm={vi.fn()} title="Cancel order?" message="Stock is returned." confirmLabel="Cancel order" pending />)

    const dialog = screen.getByRole('dialog')
    expect(within(dialog).getByRole('button', { name: 'Cancel' })).toBeDisabled()
    expect(within(dialog).getByRole('button', { name: /cancel order/i })).toBeDisabled()
  })
})

describe('OrderStatusBadge', () => {
  it.each<OrderStatus>(['Pending', 'Confirmed', 'Processing', 'Shipped', 'Delivered', 'Cancelled'])('shows the %s status by name', (status) => {
    render(<OrderStatusBadge status={status} />)

    expect(screen.getByText(status)).toBeInTheDocument()
  })
})

describe('EmptyState and ErrorState', () => {
  it('renders an empty state with its action', () => {
    render(<EmptyState title="No orders yet" description="Orders appear here." action={<button type="button">New order</button>} />)

    expect(screen.getByText('No orders yet')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'New order' })).toBeInTheDocument()
  })

  it('announces errors and offers retry only when a handler is given', async () => {
    const user = userEvent.setup()
    const onRetry = vi.fn()
    const { rerender } = render(<ErrorState message="Cannot reach the AdminFlow server." />)

    expect(screen.getByText('Could not load data')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /try again/i })).not.toBeInTheDocument()

    rerender(<ErrorState message="Cannot reach the AdminFlow server." onRetry={onRetry} />)
    await user.click(screen.getByRole('button', { name: /try again/i }))
    expect(onRetry).toHaveBeenCalledTimes(1)
  })
})

describe('Toast notifications', () => {
  function Trigger() {
    const toast = useToast()
    return (
      <>
        <button type="button" onClick={() => toast.success('Product created', 'WM-100')}>
          Success
        </button>
        <button type="button" onClick={() => toast.error('The status was not changed', 'Conflict')}>
          Failure
        </button>
      </>
    )
  }

  it('announces success politely and errors assertively, and can be dismissed', async () => {
    const user = userEvent.setup()
    render(
      <ToastProvider>
        <Trigger />
      </ToastProvider>,
    )

    await user.click(screen.getByRole('button', { name: 'Success' }))
    await user.click(screen.getByRole('button', { name: 'Failure' }))

    expect(screen.getByRole('status')).toHaveTextContent('Product created')
    expect(screen.getByRole('alert')).toHaveTextContent('The status was not changed')

    await user.click(within(screen.getByRole('status')).getByRole('button', { name: 'Dismiss notification' }))
    expect(screen.queryByRole('status')).not.toBeInTheDocument()
  })

  it('dismisses itself after a few seconds', async () => {
    vi.useFakeTimers()
    try {
      render(
        <ToastProvider>
          <Trigger />
        </ToastProvider>,
      )

      fireEvent.click(screen.getByRole('button', { name: 'Success' }))
      expect(screen.getByRole('status')).toBeInTheDocument()

      await act(async () => {
        await vi.advanceTimersByTimeAsync(5000)
      })
      expect(screen.queryByRole('status')).not.toBeInTheDocument()
    } finally {
      vi.useRealTimers()
    }
  })
})
