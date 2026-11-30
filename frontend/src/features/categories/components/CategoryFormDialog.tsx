import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { Button } from '@/components/ui/Button'
import { Dialog } from '@/components/ui/Dialog'
import { Alert } from '@/components/ui/Feedback'
import { Input, Textarea } from '@/components/ui/Field'
import { useToast } from '@/components/ui/toast-context'
import { applyServerErrors } from '@/utils/form-errors'
import { useSaveCategory, type Category } from '../api'
import { categorySchema, type CategoryFormValues } from '../schemas'

interface CategoryFormDialogProps {
  open: boolean
  onClose: () => void
  /** Edit this category; create a new one when omitted. */
  category?: Category | null
}

export function CategoryFormDialog({ open, onClose, category }: CategoryFormDialogProps) {
  return open ? <CategoryForm onClose={onClose} category={category ?? null} /> : null
}

function CategoryForm({ onClose, category }: { onClose: () => void; category: Category | null }) {
  const toast = useToast()
  const save = useSaveCategory()
  const [formError, setFormError] = useState<string | null>(null)
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors },
  } = useForm<CategoryFormValues>({
    resolver: zodResolver(categorySchema),
    defaultValues: { name: category?.name ?? '', description: category?.description ?? '' },
  })

  const submit = handleSubmit(async (values) => {
    setFormError(null)
    try {
      const saved = await save.mutateAsync({ id: category?.id, request: { name: values.name, description: values.description || null } })
      toast.success(category ? 'Category updated' : 'Category created', saved.name)
      onClose()
    } catch (error) {
      setFormError(applyServerErrors(error, setError, ['name', 'description'], { 'category.duplicate_name': 'name' }))
    }
  })

  return (
    <Dialog
      open
      onClose={onClose}
      busy={save.isPending}
      title={category ? 'Edit category' : 'New category'}
      description={category ? 'Rename or describe this category.' : 'Group related products. Category names must be unique.'}
      footer={
        <>
          <Button variant="secondary" onClick={onClose} disabled={save.isPending}>
            Cancel
          </Button>
          <Button type="submit" form="category-form" loading={save.isPending}>
            {category ? 'Save changes' : 'Create category'}
          </Button>
        </>
      }
    >
      <form id="category-form" onSubmit={submit} noValidate className="space-y-4">
        {formError && <Alert>{formError}</Alert>}
        <Input label="Name" autoComplete="off" error={errors.name?.message} {...register('name')} data-autofocus />
        <Textarea label="Description" hint="Optional, up to 500 characters." error={errors.description?.message} {...register('description')} />
      </form>
    </Dialog>
  )
}
