import { useQuery } from '@tanstack/react-query'
import { Badge } from '@/components/ui/Badge'
import { Card, CardBody, CardHeader } from '@/components/ui/Card'
import { ErrorState, Skeleton } from '@/components/ui/Feedback'
import { authApi } from '@/features/auth/services/auth-api'
import { errorMessage } from '@/services/api/api-error'
import { initials } from '@/utils/format'
import { ChangePasswordForm } from '../components/ChangePasswordForm'

export function ProfilePage() {
  // Fresh from GET /auth/me rather than the cached sign-in response, so role changes show up.
  const query = useQuery({ queryKey: ['auth', 'me'], queryFn: ({ signal }) => authApi.me(signal) })

  return (
    <div className="grid grid-cols-1 gap-6 lg:grid-cols-[minmax(0,2fr)_minmax(0,3fr)]">
      <Card>
        <CardHeader title="Account" description="Your AdminFlow profile" />
        <CardBody>
          {query.isPending ? (
            <div className="space-y-3">
              <Skeleton className="size-14 rounded-full" />
              <Skeleton className="h-5 w-48" />
              <Skeleton className="h-4 w-64" />
            </div>
          ) : query.isError ? (
            <ErrorState message={errorMessage(query.error)} onRetry={() => void query.refetch()} retrying={query.isFetching} />
          ) : (
            <div>
              <div className="flex items-center gap-4">
                <span className="flex size-14 items-center justify-center rounded-full bg-primary-600 text-lg font-semibold text-white" aria-hidden>
                  {initials(query.data.firstName, query.data.lastName)}
                </span>
                <div className="min-w-0">
                  <p className="truncate text-base font-semibold text-ink">
                    {query.data.firstName} {query.data.lastName}
                  </p>
                  <p className="truncate text-ink-subtle">{query.data.email}</p>
                </div>
              </div>
              <dl className="mt-6 divide-y divide-line border-t border-line">
                {[
                  ['First name', query.data.firstName],
                  ['Last name', query.data.lastName],
                  ['Email', query.data.email],
                ].map(([label, value]) => (
                  <div key={label} className="grid grid-cols-3 gap-4 py-3">
                    <dt className="text-ink-subtle">{label}</dt>
                    <dd className="col-span-2 break-words text-ink">{value}</dd>
                  </div>
                ))}
                <div className="grid grid-cols-3 gap-4 py-3">
                  <dt className="text-ink-subtle">Roles</dt>
                  <dd className="col-span-2 flex flex-wrap gap-1">
                    {query.data.roles.map((role) => (
                      <Badge key={role} tone={role === 'Admin' ? 'primary' : 'neutral'}>
                        {role}
                      </Badge>
                    ))}
                  </dd>
                </div>
              </dl>
              <p className="mt-4 text-xs text-ink-subtle">Contact an administrator to change your name, email or roles.</p>
            </div>
          )}
        </CardBody>
      </Card>

      <Card>
        <CardHeader title="Change password" description="Use a strong password that you do not use anywhere else." />
        <CardBody>
          <ChangePasswordForm />
        </CardBody>
      </Card>
    </div>
  )
}

export default ProfilePage
