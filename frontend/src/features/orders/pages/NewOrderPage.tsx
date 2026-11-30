import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { useNavigate, useSearchParams } from 'react-router-dom'
import { ShoppingCart, Trash2, X } from 'lucide-react'
import { PageHeader } from '@/components/shared/PageHeader'
import { SearchPicker } from '@/components/shared/SearchPicker'
import { Badge } from '@/components/ui/Badge'
import { Button } from '@/components/ui/Button'
import { Card, CardBody, CardHeader } from '@/components/ui/Card'
import { Alert, EmptyState } from '@/components/ui/Feedback'
import { Textarea } from '@/components/ui/Field'
import { useToast } from '@/components/ui/toast-context'
import { customerQueries, type Customer } from '@/features/customers/api'
import { productQueries, type Product } from '@/features/products/api'
import { errorMessage, toApiError } from '@/services/api/api-error'
import { formatCurrency, formatNumber } from '@/utils/format'
import { useCreateOrder } from '../api'

interface Line {
  product: Product
  quantity: number
}

const MAX_LINES = 100
const MAX_QUANTITY = 10_000

/**
 * Builds a CreateOrderRequest: a customer, product ids, quantities and notes. Prices, tax and
 * totals are calculated by the server when the order is placed (unit prices shown here are the
 * current catalog prices, for reference only); stock is reserved atomically by the API.
 */
export function NewOrderPage() {
  const navigate = useNavigate()
  const toast = useToast()
  const [searchParams] = useSearchParams()
  const create = useCreateOrder()

  const [customer, setCustomer] = useState<Customer | null>(null)
  const [customerTerm, setCustomerTerm] = useState('')
  const [productTerm, setProductTerm] = useState('')
  const [lines, setLines] = useState<Line[]>([])
  const [notes, setNotes] = useState('')
  const [submitted, setSubmitted] = useState(false)
  const [formError, setFormError] = useState<string | null>(null)

  // Prefill from /orders/new?customerId=… (the "New order" button on a customer page).
  const preselectedId = searchParams.get('customerId')
  const preselected = useQuery({ ...customerQueries.detail(preselectedId ?? ''), enabled: Boolean(preselectedId) && customer === null })
  const [usedPreselect, setUsedPreselect] = useState(false)
  if (!usedPreselect && preselected.data?.isActive) {
    setUsedPreselect(true)
    setCustomer(preselected.data)
  }

  const customers = useQuery({ ...customerQueries.search(customerTerm), enabled: customer === null })
  const products = useQuery(productQueries.search(productTerm))

  const addProduct = (product: Product) => {
    setLines((current) =>
      current.some((l) => l.product.id === product.id)
        ? current.map((l) => (l.product.id === product.id ? { ...l, quantity: Math.min(l.quantity + 1, MAX_QUANTITY) } : l))
        : [...current, { product, quantity: 1 }],
    )
  }

  const lineErrors = lines.map((l) =>
    !Number.isInteger(l.quantity) || l.quantity < 1 ? 'Enter a whole number of at least 1.' : l.quantity > MAX_QUANTITY ? `Use at most ${formatNumber(MAX_QUANTITY)}.` : null,
  )
  const errors = {
    customer: customer ? null : 'Choose a customer.',
    lines: lines.length === 0 ? 'Add at least one product.' : lines.length > MAX_LINES ? `An order can have at most ${MAX_LINES} products.` : null,
    notes: notes.length > 1000 ? 'Use at most 1000 characters.' : null,
  }
  const isValid = !errors.customer && !errors.lines && !errors.notes && lineErrors.every((e) => e === null)

  const submit = async () => {
    setSubmitted(true)
    setFormError(null)
    if (!isValid || !customer) return

    try {
      const order = await create.mutateAsync({
        customerId: customer.id,
        notes: notes.trim() || null,
        items: lines.map((l) => ({ productId: l.product.id, quantity: l.quantity })),
      })
      toast.success('Order created', `${order.orderNumber} · ${formatCurrency(order.totalAmount)}`)
      void navigate(`/orders/${order.id}`, { replace: true })
    } catch (error) {
      const apiError = toApiError(error)
      // 409 insufficient stock / 400 inactive products: refresh product data so stock is current.
      if (apiError.kind === 'conflict' || apiError.kind === 'validation') void products.refetch()
      setFormError(errorMessage(error))
    }
  }

  return (
    <>
      <PageHeader
        title="New order"
        back={{ to: '/orders', label: 'Orders' }}
        description="Choose a customer and products. Prices, tax and totals are calculated by the server when you place the order, and stock is reserved at that moment."
      />

      <div className="grid grid-cols-1 gap-6 xl:grid-cols-[minmax(0,1fr)_minmax(0,1.4fr)]">
        <div className="space-y-6">
          <Card>
            <CardHeader title="1. Customer" description="Only active customers can order." />
            <CardBody>
              {customer ? (
                <div className="flex items-center justify-between gap-3 rounded-control border border-primary-200 bg-primary-50 px-3 py-2.5">
                  <div className="min-w-0">
                    <p className="font-medium text-ink">
                      {customer.firstName} {customer.lastName}
                    </p>
                    <p className="truncate text-xs text-ink-subtle">{customer.email}</p>
                  </div>
                  <Button variant="ghost" size="sm" icon={<X className="size-4" aria-hidden />} onClick={() => setCustomer(null)}>
                    Change
                  </Button>
                </div>
              ) : (
                <SearchPicker
                  label="Search customers"
                  placeholder="Name, email or phone"
                  term={customerTerm}
                  onTermChange={setCustomerTerm}
                  items={customers.data}
                  isFetching={customers.isFetching}
                  errorText={customers.isError ? errorMessage(customers.error) : undefined}
                  itemKey={(c) => c.id}
                  onSelect={setCustomer}
                  emptyText="No active customers match."
                  renderItem={(c) => (
                    <>
                      <span className="min-w-0">
                        <span className="block font-medium text-ink">
                          {c.firstName} {c.lastName}
                        </span>
                        <span className="block truncate text-xs text-ink-subtle">{c.email}</span>
                      </span>
                      <span className="shrink-0 text-xs text-ink-subtle">{formatNumber(c.orderCount)} orders</span>
                    </>
                  )}
                />
              )}
              {submitted && errors.customer && (
                <p role="alert" className="mt-2 text-xs text-danger-700">
                  {errors.customer}
                </p>
              )}
            </CardBody>
          </Card>

          <Card>
            <CardHeader title="2. Add products" description="Active products only. Select a product to add it." />
            <CardBody>
              <SearchPicker
                label="Search products"
                placeholder="Name or SKU"
                term={productTerm}
                onTermChange={setProductTerm}
                items={products.data}
                isFetching={products.isFetching}
                errorText={products.isError ? errorMessage(products.error) : undefined}
                itemKey={(p) => p.id}
                onSelect={addProduct}
                isDisabled={(p) => p.stockQuantity === 0}
                emptyText="No active products match."
                renderItem={(p) => (
                  <>
                    <span className="min-w-0">
                      <span className="block font-medium text-ink">{p.name}</span>
                      <span className="block text-xs text-ink-subtle">
                        {p.sku} · {formatCurrency(p.price)}
                      </span>
                    </span>
                    {p.stockQuantity === 0 ? <Badge tone="danger">Out of stock</Badge> : <span className="shrink-0 text-xs text-ink-subtle">{formatNumber(p.stockQuantity)} in stock</span>}
                  </>
                )}
              />
            </CardBody>
          </Card>
        </div>

        <Card>
          <CardHeader title="3. Review order" description="Quantities can be changed until you place the order." />
          <CardBody className="space-y-4">
            {formError && <Alert>{formError}</Alert>}

            {lines.length === 0 ? (
              <EmptyState icon={<ShoppingCart className="size-5" aria-hidden />} title="No products yet" description="Search for products on the left and select them to add." />
            ) : (
              <ul className="divide-y divide-line rounded-control border border-line">
                {lines.map((line, index) => {
                  const overStock = line.quantity > line.product.stockQuantity
                  const inputId = `qty-${line.product.id}`
                  return (
                    <li key={line.product.id} className="flex flex-wrap items-center gap-3 px-3 py-3">
                      <div className="min-w-0 flex-1">
                        <p className="font-medium text-ink">{line.product.name}</p>
                        <p className="text-xs text-ink-subtle">
                          {line.product.sku} · {formatCurrency(line.product.price)} each · {formatNumber(line.product.stockQuantity)} in stock
                        </p>
                        {(lineErrors[index] ?? (overStock ? 'More than the current stock: the server will reject this unless stock is added.' : null)) && (
                          <p role="alert" className={lineErrors[index] ? 'mt-1 text-xs text-danger-700' : 'mt-1 text-xs text-warning-700'}>
                            {lineErrors[index] ?? 'More than the current stock: the server will reject this unless stock is added.'}
                          </p>
                        )}
                      </div>
                      <label htmlFor={inputId} className="sr-only">
                        Quantity of {line.product.name}
                      </label>
                      <input
                        id={inputId}
                        type="number"
                        inputMode="numeric"
                        min={1}
                        max={MAX_QUANTITY}
                        step={1}
                        value={Number.isNaN(line.quantity) ? '' : line.quantity}
                        aria-invalid={lineErrors[index] ? true : undefined}
                        onChange={(e) => {
                          const quantity = e.target.valueAsNumber
                          setLines((current) => current.map((l, i) => (i === index ? { ...l, quantity } : l)))
                        }}
                        className="h-9 w-24 rounded-control border border-line-strong px-2 text-right text-sm tabular-nums focus:border-primary-500 focus:ring-2 focus:ring-primary-100 focus:outline-none"
                      />
                      <Button
                        variant="ghost"
                        size="sm"
                        aria-label={`Remove ${line.product.name}`}
                        icon={<Trash2 className="size-4" aria-hidden />}
                        onClick={() => setLines((current) => current.filter((_, i) => i !== index))}
                      />
                    </li>
                  )
                })}
              </ul>
            )}
            {submitted && errors.lines && (
              <p role="alert" className="text-xs text-danger-700">
                {errors.lines}
              </p>
            )}

            <Textarea label="Notes" hint="Optional, up to 1000 characters." rows={2} value={notes} onChange={(e) => setNotes(e.target.value)} error={errors.notes ?? undefined} />

            <div className="flex flex-col-reverse gap-3 border-t border-line pt-4 sm:flex-row sm:items-center sm:justify-between">
              <p className="text-xs text-ink-subtle">Subtotal, tax and total are calculated by the server and shown on the order once it is placed.</p>
              <Button onClick={() => void submit()} loading={create.isPending} icon={<ShoppingCart className="size-4" aria-hidden />}>
                Place order
              </Button>
            </div>
          </CardBody>
        </Card>
      </div>
    </>
  )
}

export default NewOrderPage
