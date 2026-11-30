import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { Link, useNavigate, useSearchParams } from 'react-router-dom'
import { KeyRound } from 'lucide-react'
import { BrandMark } from '@/components/shared/BrandMark'
import { Button } from '@/components/ui/Button'
import { Alert } from '@/components/ui/Feedback'
import { Input, PasswordInput } from '@/components/ui/Field'
import { useToast } from '@/components/ui/toast-context'
import { applyServerErrors } from '@/utils/form-errors'
import { setupPasswordSchema } from '../schemas'
import { authApi } from '../services/auth-api'
import type { SetupPasswordRequest } from '../types/auth'

/**
 * Invitation landing page: /setup-password?email=…&token=… (the link an administrator shares after
 * creating the account). The token is single-use and expires; the account has no password until
 * this succeeds.
 */
export function SetupPasswordPage() {
  const [params] = useSearchParams()
  const navigate = useNavigate()
  const toast = useToast()
  const [formError, setFormError] = useState<string | null>(null)
  const linkToken = params.get('token') ?? ''

  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<SetupPasswordRequest>({
    resolver: zodResolver(setupPasswordSchema),
    defaultValues: { email: params.get('email') ?? '', token: linkToken, newPassword: '', confirmNewPassword: '' },
    mode: 'onTouched',
  })

  const submit = handleSubmit(async (values) => {
    setFormError(null)
    try {
      await authApi.setupPassword(values)
      toast.success('Password set', 'Sign in with your new password.')
      void navigate('/login', { replace: true })
    } catch (error) {
      setFormError(applyServerErrors(error, setError, ['email', 'newPassword', 'confirmNewPassword']))
    }
  })

  return (
    <main className="flex min-h-dvh items-center justify-center px-4 py-12">
      <div className="w-full max-w-sm">
        <BrandMark />
        <h1 className="mt-8 text-2xl font-semibold tracking-tight text-ink">Set your password</h1>
        <p className="mt-1.5 text-ink-subtle">Finish your AdminFlow invitation by choosing a password.</p>

        <form onSubmit={submit} noValidate className="mt-6 space-y-4">
          {formError && <Alert>{formError}</Alert>}
          <Input label="Email" type="email" autoComplete="username" error={errors.email?.message} {...register('email')} />
          {/* The setup code normally arrives in the link; it can be pasted if it was sent separately. */}
          <Input
            label="Setup code"
            autoComplete="off"
            type={linkToken ? 'hidden' : 'text'}
            containerClassName={linkToken ? 'hidden' : undefined}
            error={errors.token?.message}
            {...register('token')}
          />
          <PasswordInput
            label="New password"
            autoComplete="new-password"
            hint="At least 8 characters with upper and lower case letters, a digit and a symbol."
            error={errors.newPassword?.message}
            {...register('newPassword')}
          />
          <PasswordInput label="Confirm new password" autoComplete="new-password" error={errors.confirmNewPassword?.message} {...register('confirmNewPassword')} />
          <Button type="submit" size="lg" className="w-full" loading={isSubmitting} icon={<KeyRound className="size-4" aria-hidden />}>
            Set password
          </Button>
        </form>

        <p className="mt-6 text-center text-sm text-ink-subtle">
          Already set up?{' '}
          <Link to="/login" className="font-medium text-primary-700 hover:underline">
            Sign in
          </Link>
        </p>
      </div>
    </main>
  )
}

export default SetupPasswordPage
