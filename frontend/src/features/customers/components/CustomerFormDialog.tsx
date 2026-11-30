import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { Button } from '@/components/ui/Button'
import { Dialog } from '@/components/ui/Dialog'
import { Alert } from '@/components/ui/Feedback'
import { Input } from '@/components/ui/Field'
import { useToast } from '@/components/ui/toast-context'
import { applyServerErrors } from '@/utils/form-errors'
import { useSaveCustomer, type Customer } from '../api'
import { customerSchema, type CustomerFormValues } from '../schemas'

interface CustomerFormDialogProps {
  open: boolean
  onClose: () => void
  customer?: Customer | null
  onSaved?: (customer: Customer) => void
}

export function CustomerFormDialog({ open, onClose, customer, onSaved }: CustomerFormDialogProps) {
  return open ? <CustomerForm onClose={onClose} customer={customer ?? null} onSaved={onSaved} /> : null
}

const blankToNull = (value: string) => (value ? value : null)

function CustomerForm({ onClose, customer, onSaved }: { onClose: () => void; customer: Customer | null; onSaved?: (customer: Customer) => void }) {
  const toast = useToast()
  const save = useSaveCustomer()
  const [formError, setFormError] = useState<string | null>(null)
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors },
  } = useForm<CustomerFormValues>({
    resolver: zodResolver(customerSchema),
    defaultValues: {
      firstName: customer?.firstName ?? '',
      lastName: customer?.lastName ?? '',
      email: customer?.email ?? '',
      phoneNumber: customer?.phoneNumber ?? '',
      address: customer?.address ?? '',
      city: customer?.city ?? '',
      country: customer?.country ?? '',
    },
  })

  const submit = handleSubmit(async (values) => {
    setFormError(null)
    try {
      const saved = await save.mutateAsync({
        id: customer?.id,
        request: {
          firstName: values.firstName,
          lastName: values.lastName,
          email: values.email,
          phoneNumber: blankToNull(values.phoneNumber),
          address: blankToNull(values.address),
          city: blankToNull(values.city),
          country: blankToNull(values.country),
        },
      })
      toast.success(customer ? 'Customer updated' : 'Customer created', `${saved.firstName} ${saved.lastName}`)
      onSaved?.(saved)
      onClose()
    } catch (error) {
      setFormError(applyServerErrors(error, setError, ['firstName', 'lastName', 'email', 'phoneNumber', 'address', 'city', 'country']))
    }
  })

  return (
    <Dialog
      open
      onClose={onClose}
      busy={save.isPending}
      size="lg"
      title={customer ? 'Edit customer' : 'New customer'}
      footer={
        <>
          <Button variant="secondary" onClick={onClose} disabled={save.isPending}>
            Cancel
          </Button>
          <Button type="submit" form="customer-form" loading={save.isPending}>
            {customer ? 'Save changes' : 'Create customer'}
          </Button>
        </>
      }
    >
      <form id="customer-form" onSubmit={submit} noValidate className="grid grid-cols-1 gap-4 sm:grid-cols-2">
        {formError && (
          <div className="sm:col-span-2">
            <Alert>{formError}</Alert>
          </div>
        )}
        <Input label="First name" autoComplete="off" error={errors.firstName?.message} {...register('firstName')} data-autofocus />
        <Input label="Last name" autoComplete="off" error={errors.lastName?.message} {...register('lastName')} />
        <Input label="Email" type="email" autoComplete="off" error={errors.email?.message} {...register('email')} />
        <Input label="Phone" type="tel" autoComplete="off" hint="Optional." error={errors.phoneNumber?.message} {...register('phoneNumber')} />
        <Input label="Address" autoComplete="off" hint="Optional." error={errors.address?.message} containerClassName="sm:col-span-2" {...register('address')} />
        <Input label="City" autoComplete="off" error={errors.city?.message} {...register('city')} />
        <Input label="Country" autoComplete="off" error={errors.country?.message} {...register('country')} />
      </form>
    </Dialog>
  )
}
