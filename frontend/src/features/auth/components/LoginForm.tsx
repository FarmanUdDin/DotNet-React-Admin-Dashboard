import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { LogIn } from 'lucide-react'
import { Button } from '@/components/ui/Button'
import { Alert } from '@/components/ui/Feedback'
import { Input, PasswordInput } from '@/components/ui/Field'
import { errorMessage } from '@/services/api/api-error'
import { loginSchema } from '../schemas'
import type { LoginRequest } from '../types/auth'


interface LoginFormProps {
  onSubmit: (request: LoginRequest) => Promise<unknown>
}

export function LoginForm({ onSubmit }: LoginFormProps) {
  const [serverError, setServerError] = useState<string | null>(null)
  const {
    register,
    handleSubmit,
    formState: { errors, isSubmitting },
  } = useForm<LoginRequest>({
    resolver: zodResolver(loginSchema),
    defaultValues: { email: '', password: '' },
    mode: 'onTouched',
  })

  const submit = handleSubmit(async (values) => {
    setServerError(null)
    try {
      await onSubmit(values)
    } catch (error) {
      // 401 is deliberately generic on the server ("email or password is incorrect, or the
      // account is temporarily locked"); 403 explains a deactivated account; 429 asks to wait.
      setServerError(errorMessage(error))
    }
  })

  return (
    <form onSubmit={submit} noValidate className="space-y-5" aria-describedby={serverError ? 'login-error' : undefined}>
      {serverError && (
        <div id="login-error">
          <Alert>{serverError}</Alert>
        </div>
      )}

      <Input
        label="Email"
        type="email"
        autoComplete="username"
        inputMode="email"
        placeholder="you@company.com"
        error={errors.email?.message}
        {...register('email')}
      />

      <PasswordInput
        label="Password"
        autoComplete="current-password"
        placeholder="Your password"
        error={errors.password?.message}
        {...register('password')}
      />

      <Button type="submit" size="lg" className="w-full" loading={isSubmitting} icon={<LogIn className="size-4" aria-hidden />}>
        {isSubmitting ? 'Signing in…' : 'Sign in'}
      </Button>
    </form>
  )
}
