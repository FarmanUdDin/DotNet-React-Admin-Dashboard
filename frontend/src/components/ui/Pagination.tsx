import { ChevronLeft, ChevronRight } from 'lucide-react'
import { formatNumber } from '@/utils/format'
import { Button } from './Button'

interface PaginationProps {
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
  onPageChange: (page: number) => void
  disabled?: boolean
}

export function Pagination({ page, pageSize, totalCount, totalPages, onPageChange, disabled }: PaginationProps) {
  if (totalCount === 0) {
    return null
  }

  const first = (page - 1) * pageSize + 1
  const last = Math.min(page * pageSize, totalCount)

  return (
    <nav aria-label="Pagination" className="flex flex-wrap items-center justify-between gap-3 border-t border-line px-4 py-3">
      <p className="text-sm text-ink-subtle">
        Showing <span className="font-medium text-ink">{formatNumber(first)}</span>–
        <span className="font-medium text-ink">{formatNumber(last)}</span> of{' '}
        <span className="font-medium text-ink">{formatNumber(totalCount)}</span>
      </p>
      <div className="flex items-center gap-2">
        <Button
          variant="secondary"
          size="sm"
          onClick={() => onPageChange(page - 1)}
          disabled={disabled === true || page <= 1}
          icon={<ChevronLeft className="size-4" aria-hidden />}
          aria-label="Previous page"
        >
          <span className="hidden sm:inline">Previous</span>
        </Button>
        <span className="text-sm text-ink-muted" aria-current="page">
          Page {page} of {Math.max(totalPages, 1)}
        </span>
        <Button
          variant="secondary"
          size="sm"
          onClick={() => onPageChange(page + 1)}
          disabled={disabled === true || page >= totalPages}
          aria-label="Next page"
        >
          <span className="hidden sm:inline">Next</span>
          <ChevronRight className="size-4" aria-hidden />
        </Button>
      </div>
    </nav>
  )
}
