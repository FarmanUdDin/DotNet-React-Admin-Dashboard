import { useState } from 'react'
import { useForm, useWatch } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { Minus, Plus } from 'lucide-react'
import { Button } from '@/components/ui/Button'
import { Dialog } from '@/components/ui/Dialog'
import { Alert } from '@/components/ui/Feedback'
import { Input } from '@/components/ui/Field'
import { useToast } from '@/components/ui/toast-context'
import { toApiError } from '@/services/api/api-error'
import { cn } from '@/utils/cn'
import { formatNumber } from '@/utils/format'
import { useAdjustStock, type Product } from '../api'
import { stockAdjustmentSchema, type StockAdjustmentValues } from '../schemas'

export function StockAdjustmentDialog({ product, onClose }: { product: Product | null; onClose: () => void }) {
  return product ? <StockAdjustmentForm product={product} onClose={onClose} /> : null
}

/**
 * Relative stock change (receive or remove). The API applies it atomically and rejects it if
 * stock would go negative, so the preview here is informational only.
 */
function StockAdjustmentForm({ product, onClose }: { product: Product; onClose: () => void }) {
  const toast = useToast()
  const adjust = useAdjustStock()
  const [formError, setFormError] = useState<string | null>(null)
  const { register, handleSubmit, control, setValue, formState: { errors } } = useForm<StockAdjustmentValues>({
    resolver: zodResolver(stockAdjustmentSchema),
    defaultValues: { direction: 'add', quantity: undefined },
  })

  const direction = useWatch({ control, name: 'direction' })
  const quantity = useWatch({ control, name: 'quantity' })
  const change = Number.isFinite(quantity) && quantity > 0 ? (direction === 'add' ? quantity : -quantity) : 0
  const projected = product.stockQuantity + change

  const submit = handleSubmit(async (values) => {
    setFormError(null)
    try {
      const result = await adjust.mutateAsync({ id: product.id, quantityChange: values.direction === 'add' ? values.quantity : -values.quantity })
      toast.success('Stock updated', `${result.sku}: ${formatNumber(result.stockQuantity)} in stock`)
      onClose()
    } catch (error) {
      // 409 product.insufficient_stock carries the real current quantity in its message.
      setFormError(toApiError(error).message)
    }
  })

  return (
    <Dialog
      open
      onClose={onClose}
      busy={adjust.isPending}
      size="sm"
      title="Adjust stock"
      description={
        <>
          {product.name} · <span className="font-medium text-ink">{formatNumber(product.stockQuantity)}</span> in stock
        </>
      }
      footer={
        <>
          <Button variant="secondary" onClick={onClose} disabled={adjust.isPending}>
            Cancel
          </Button>
          <Button type="submit" form="stock-form" loading={adjust.isPending}>
            Apply adjustment
          </Button>
        </>
      }
    >
      <form id="stock-form" onSubmit={submit} noValidate className="space-y-4">
        {formError && <Alert>{formError}</Alert>}
        <fieldset>
          <legend className="mb-1.5 text-sm font-medium text-ink">Adjustment</legend>
          <div className="grid grid-cols-2 gap-2">
            {(
              [
                { value: 'add', label: 'Receive stock', icon: Plus },
                { value: 'remove', label: 'Remove stock', icon: Minus },
              ] as const
            ).map(({ value, label, icon: Icon }) => (
              <label
                key={value}
                className={cn(
                  'flex cursor-pointer items-center gap-2 rounded-control border px-3 py-2 text-sm font-medium has-[:focus-visible]:ring-2 has-[:focus-visible]:ring-primary-500',
                  direction === value ? 'border-primary-500 bg-primary-50 text-primary-700' : 'border-line-strong text-ink-muted hover:bg-surface-muted',
                )}
              >
                <input type="radio" value={value} className="sr-only" {...register('direction')} onChange={() => setValue('direction', value)} checked={direction === value} />
                <Icon className="size-4" aria-hidden />
                {label}
              </label>
            ))}
          </div>
        </fieldset>
        <Input
          label="Quantity"
          type="number"
          inputMode="numeric"
          step="1"
          min="1"
          error={errors.quantity?.message}
          {...register('quantity', { valueAsNumber: true })}
          data-autofocus
        />
        <p className={cn('text-sm', projected < 0 ? 'text-danger-700' : 'text-ink-subtle')} aria-live="polite">
          Stock after adjustment: <span className="font-medium tabular-nums">{formatNumber(projected)}</span>
          {projected < 0 && ' (not allowed: stock cannot go below zero)'}
        </p>
      </form>
    </Dialog>
  )
}
