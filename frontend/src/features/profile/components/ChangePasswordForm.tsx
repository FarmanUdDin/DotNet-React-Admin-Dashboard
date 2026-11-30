import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { KeyRound } from 'lucide-react'
import { Button } from '@/components/ui/Button'
import { Alert } from '@/components/ui/Feedback'
import { PasswordInput } from '@/components/ui/Field'
import { useAuth } from '@/features/auth/hooks/auth-context'
import { authApi } from '@/features/auth/services/auth-api'
import type { ChangePasswordRequest } from '@/features/auth/types/auth'
import { toApiError } from '@/services/api/api-error'
import { changePasswordSchema } from '../schemas'


const fields = ['currentPassword', 'newPassword', 'confirmNewPassword'] as const

export function ChangePasswordForm() {
  const { endSessionLocally } = useAuth()
  const [formError, setFormError] = useState<string | null>(null)
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<ChangePasswordRequest>({
    resolver: zodResolver(changePasswordSchema),
    defaultValues: { currentPassword: '', newPassword: '', confirmNewPassword: '' },
    mode: 'onTouched',
  })

  const submit = handleSubmit(async (values) => {
    setFormError(null)
    try {
      await authApi.changePassword(values)
    } catch (error) {
      const apiError = toApiError(error)
      let mapped = false
      for (const field of fields) {
        const message = apiError.fieldError(field)
        if (message) {
          setError(field, { type: 'server', message })
          mapped = true
        }
      }

      if (!mapped) setFormError(apiError.message)
      return
    }

    // The API revoked every session and rotated the security stamp. Ending the local session sends
    // the user to /login (and back to this page after signing in) with an explanation.
    endSessionLocally('Your password was changed and every session was signed out. Sign in with your new password.')
  })

  return (
    <form onSubmit={submit} noValidate className="max-w-md space-y-4">
      {formError && <Alert>{formError}</Alert>}
      <PasswordInput label="Current password" autoComplete="current-password" error={errors.currentPassword?.message} {...register('currentPassword')} />
      <PasswordInput
        label="New password"
        autoComplete="new-password"
        hint="At least 8 characters with upper and lower case letters, a digit and a symbol."
        error={errors.newPassword?.message}
        {...register('newPassword')}
      />
      <PasswordInput label="Confirm new password" autoComplete="new-password" error={errors.confirmNewPassword?.message} {...register('confirmNewPassword')} />
      <p className="text-xs text-ink-subtle">Changing your password signs you out on every device.</p>
      <Button type="submit" loading={isSubmitting} icon={<KeyRound className="size-4" aria-hidden />}>
        Change password
      </Button>
    </form>
  )
}
