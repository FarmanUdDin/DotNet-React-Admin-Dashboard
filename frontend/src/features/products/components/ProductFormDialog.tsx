import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { Button } from '@/components/ui/Button'
import { Dialog } from '@/components/ui/Dialog'
import { Alert } from '@/components/ui/Feedback'
import { Input, Select, Textarea } from '@/components/ui/Field'
import { useToast } from '@/components/ui/toast-context'
import { categoryQueries } from '@/features/categories/api'
import { applyServerErrors } from '@/utils/form-errors'
import { useCreateProduct, useUpdateProduct, type Product } from '../api'
import { productSchema, type ProductFormValues } from '../schemas'

interface ProductFormDialogProps {
  open: boolean
  onClose: () => void
  /** Edit this product; create a new one when omitted. */
  product?: Product | null
}

export function ProductFormDialog({ open, onClose, product }: ProductFormDialogProps) {
  return open ? <ProductForm onClose={onClose} product={product ?? null} /> : null
}

function ProductForm({ onClose, product }: { onClose: () => void; product: Product | null }) {
  const toast = useToast()
  const create = useCreateProduct()
  const update = useUpdateProduct()
  const pending = create.isPending || update.isPending
  const categories = useQuery(categoryQueries.options())
  const [formError, setFormError] = useState<string | null>(null)

  const {
    register,
    handleSubmit,
    setError,
    formState: { errors },
  } = useForm<ProductFormValues>({
    resolver: zodResolver(productSchema),
    defaultValues: {
      name: product?.name ?? '',
      sku: product?.sku ?? '',
      categoryId: product?.categoryId ?? '',
      price: product?.price,
      initialStock: product ? 0 : undefined,
      description: product?.description ?? '',
    },
  })

  // Active categories, plus the product's current one even if it has since been deactivated.
  const categoryOptions = (categories.data ?? [])
    .filter((c) => c.isActive || c.id === product?.categoryId)
    .map((c) => ({ value: c.id, label: c.isActive ? c.name : `${c.name} (inactive)` }))

  const submit = handleSubmit(async (values) => {
    setFormError(null)
    const request = {
      name: values.name,
      sku: values.sku,
      categoryId: values.categoryId,
      price: values.price,
      description: values.description || null,
    }

    try {
      const saved = product
        ? await update.mutateAsync({ id: product.id, request })
        : await create.mutateAsync({ ...request, initialStock: values.initialStock })
      toast.success(product ? 'Product updated' : 'Product created', `${saved.name} (${saved.sku})`)
      onClose()
    } catch (error) {
      setFormError(
        applyServerErrors(error, setError, ['name', 'sku', 'categoryId', 'price', 'initialStock', 'description'], {
          'product.duplicate_sku': 'sku',
        }),
      )
    }
  })

  return (
    <Dialog
      open
      onClose={onClose}
      busy={pending}
      size="lg"
      title={product ? 'Edit product' : 'New product'}
      description={
        product
          ? 'Changing the price affects new orders only; existing orders keep the price they were placed at. Use “Adjust stock” to change quantities.'
          : 'Add a product to the catalog. SKUs are unique and stored in upper case.'
      }
      footer={
        <>
          <Button variant="secondary" onClick={onClose} disabled={pending}>
            Cancel
          </Button>
          <Button type="submit" form="product-form" loading={pending}>
            {product ? 'Save changes' : 'Create product'}
          </Button>
        </>
      }
    >
      <form id="product-form" onSubmit={submit} noValidate className="grid grid-cols-1 gap-4 sm:grid-cols-2">
        {formError && (
          <div className="sm:col-span-2">
            <Alert>{formError}</Alert>
          </div>
        )}
        <Input label="Name" autoComplete="off" error={errors.name?.message} containerClassName="sm:col-span-2" {...register('name')} data-autofocus />
        <Input label="SKU" autoComplete="off" className="uppercase" error={errors.sku?.message} {...register('sku')} />
        <Select
          label="Category"
          error={errors.categoryId?.message ?? (categories.isError ? 'Categories could not be loaded.' : undefined)}
          disabled={categories.isPending}
          options={[{ value: '', label: categories.isPending ? 'Loading categories…' : 'Choose a category' }, ...categoryOptions]}
          {...register('categoryId')}
        />
        <Input label="Price" type="number" inputMode="decimal" step="0.01" min="0" error={errors.price?.message} {...register('price', { valueAsNumber: true })} />
        {product ? (
          <Input label="Stock on hand" value={String(product.stockQuantity)} readOnly disabled hint="Change stock with “Adjust stock”." />
        ) : (
          <Input
            label="Opening stock"
            type="number"
            inputMode="numeric"
            step="1"
            min="0"
            error={errors.initialStock?.message}
            {...register('initialStock', { valueAsNumber: true })}
          />
        )}
        <Textarea label="Description" rows={3} hint="Optional." error={errors.description?.message} containerClassName="sm:col-span-2" {...register('description')} />
      </form>
    </Dialog>
  )
}
