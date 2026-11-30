import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { Button } from '@/components/ui/Button'
import { Dialog } from '@/components/ui/Dialog'
import { Alert } from '@/components/ui/Feedback'
import { Input } from '@/components/ui/Field'
import { useToast } from '@/components/ui/toast-context'
import { useAuth } from '@/features/auth/hooks/auth-context'
import { applyServerErrors } from '@/utils/form-errors'
import { useCreateUser, useSetUserRoles, useUpdateUser, type CreatedUser, type UserDetails } from '../api'
import { createUserSchema, rolesSchema, userDetailsSchema, type CreateUserValues, type RolesValues, type UserDetailsValues } from '../schemas'
import { RoleCheckboxes } from './RoleCheckboxes'

/** Create a user: name, email and roles. No password: the API returns an invitation instead. */
export function CreateUserDialog({ open, onClose, onCreated }: { open: boolean; onClose: () => void; onCreated: (created: CreatedUser) => void }) {
  return open ? <CreateUserForm onClose={onClose} onCreated={onCreated} /> : null
}

function CreateUserForm({ onClose, onCreated }: { onClose: () => void; onCreated: (created: CreatedUser) => void }) {
  const create = useCreateUser()
  const [formError, setFormError] = useState<string | null>(null)
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors },
  } = useForm<CreateUserValues>({
    resolver: zodResolver(createUserSchema),
    defaultValues: { firstName: '', lastName: '', email: '', roles: ['Staff'] },
  })

  const submit = handleSubmit(async (values) => {
    setFormError(null)
    try {
      onCreated(await create.mutateAsync(values))
    } catch (error) {
      setFormError(applyServerErrors(error, setError, ['firstName', 'lastName', 'email', 'roles'], { 'user.duplicate_email': 'email' }))
    }
  })

  return (
    <Dialog
      open
      onClose={onClose}
      busy={create.isPending}
      title="New user"
      description="The user receives an invitation link to set their own password. Nobody else ever sees or chooses it."
      footer={
        <>
          <Button variant="secondary" onClick={onClose} disabled={create.isPending}>
            Cancel
          </Button>
          <Button type="submit" form="create-user-form" loading={create.isPending}>
            Create user
          </Button>
        </>
      }
    >
      <form id="create-user-form" onSubmit={submit} noValidate className="grid grid-cols-1 gap-4 sm:grid-cols-2">
        {formError && (
          <div className="sm:col-span-2">
            <Alert>{formError}</Alert>
          </div>
        )}
        <Input label="First name" autoComplete="off" error={errors.firstName?.message} {...register('firstName')} data-autofocus />
        <Input label="Last name" autoComplete="off" error={errors.lastName?.message} {...register('lastName')} />
        <Input label="Email" type="email" autoComplete="off" error={errors.email?.message} containerClassName="sm:col-span-2" {...register('email')} />
        <div className="sm:col-span-2">
          <RoleCheckboxes register={register('roles')} error={errors.roles?.message} />
        </div>
      </form>
    </Dialog>
  )
}

/** Edit name and email (roles and status have their own actions). */
export function EditUserDialog({ user, onClose }: { user: UserDetails | null; onClose: () => void }) {
  return user ? <EditUserForm user={user} onClose={onClose} /> : null
}

function EditUserForm({ user, onClose }: { user: UserDetails; onClose: () => void }) {
  const toast = useToast()
  const update = useUpdateUser()
  const [formError, setFormError] = useState<string | null>(null)
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors },
  } = useForm<UserDetailsValues>({
    resolver: zodResolver(userDetailsSchema),
    defaultValues: { firstName: user.firstName, lastName: user.lastName, email: user.email },
  })

  const submit = handleSubmit(async (values) => {
    setFormError(null)
    try {
      const saved = await update.mutateAsync({ id: user.id, request: values })
      toast.success('User updated', saved.email)
      onClose()
    } catch (error) {
      setFormError(applyServerErrors(error, setError, ['firstName', 'lastName', 'email'], { 'user.duplicate_email': 'email' }))
    }
  })

  return (
    <Dialog
      open
      onClose={onClose}
      busy={update.isPending}
      title="Edit user"
      description="Changing the email also changes the user's sign-in name and signs them out of current sessions."
      footer={
        <>
          <Button variant="secondary" onClick={onClose} disabled={update.isPending}>
            Cancel
          </Button>
          <Button type="submit" form="edit-user-form" loading={update.isPending}>
            Save changes
          </Button>
        </>
      }
    >
      <form id="edit-user-form" onSubmit={submit} noValidate className="grid grid-cols-1 gap-4 sm:grid-cols-2">
        {formError && (
          <div className="sm:col-span-2">
            <Alert>{formError}</Alert>
          </div>
        )}
        <Input label="First name" error={errors.firstName?.message} {...register('firstName')} data-autofocus />
        <Input label="Last name" error={errors.lastName?.message} {...register('lastName')} />
        <Input label="Email" type="email" error={errors.email?.message} containerClassName="sm:col-span-2" {...register('email')} />
      </form>
    </Dialog>
  )
}

/** Replace a user's roles. Removing your own Admin role is blocked here and by the API. */
export function RolesDialog({ user, onClose }: { user: UserDetails | null; onClose: () => void }) {
  return user ? <RolesForm user={user} onClose={onClose} /> : null
}

function RolesForm({ user, onClose }: { user: UserDetails; onClose: () => void }) {
  const toast = useToast()
  const { user: me } = useAuth()
  const setRoles = useSetUserRoles()
  const [formError, setFormError] = useState<string | null>(null)
  const isSelf = me?.id === user.id
  const lockedAdmin = isSelf && user.roles.includes('Admin')
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors },
  } = useForm<RolesValues>({ resolver: zodResolver(rolesSchema), defaultValues: { roles: user.roles } })

  const submit = handleSubmit(async (values) => {
    setFormError(null)
    // A disabled checkbox is not submitted; keep your own Admin role explicitly.
    const roles = lockedAdmin && !values.roles.includes('Admin') ? [...values.roles, 'Admin' as const] : values.roles
    try {
      const saved = await setRoles.mutateAsync({ id: user.id, roles })
      toast.success('Roles updated', `${saved.email}: ${saved.roles.join(', ')}`)
      onClose()
    } catch (error) {
      // 409 user.self_lockout / user.last_active_admin come back as form-level messages.
      setFormError(applyServerErrors(error, setError, ['roles']))
    }
  })

  return (
    <Dialog
      open
      onClose={onClose}
      busy={setRoles.isPending}
      title={`Roles for ${user.firstName} ${user.lastName}`}
      description="Changes apply immediately: the user's current access token stops working and their next request picks up the new roles."
      footer={
        <>
          <Button variant="secondary" onClick={onClose} disabled={setRoles.isPending}>
            Cancel
          </Button>
          <Button type="submit" form="roles-form" loading={setRoles.isPending}>
            Save roles
          </Button>
        </>
      }
    >
      <form id="roles-form" onSubmit={submit} noValidate className="space-y-4">
        {formError && <Alert>{formError}</Alert>}
        <RoleCheckboxes
          register={register('roles')}
          error={errors.roles?.message}
          locked={lockedAdmin ? ['Admin'] : []}
          lockedReason="You cannot remove your own Admin role."
        />
      </form>
    </Dialog>
  )
}
