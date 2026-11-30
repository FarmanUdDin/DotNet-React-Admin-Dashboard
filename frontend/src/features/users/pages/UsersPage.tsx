import { ActiveBadge, Badge } from '@/components/ui/Badge'
import { activeFilter } from '@/components/shared/list-filters'
import { ResourceListPage, type Column } from '@/components/shared/ResourceListPage'
import type { RoleName } from '@/types/api'
import { formatDate } from '@/utils/format'

/** UserDetailsResponse (never contains password hashes, stamps or tokens). */
export interface UserDetails {
  id: string
  firstName: string
  lastName: string
  email: string
  isActive: boolean
  isLockedOut: boolean
  roles: RoleName[]
  createdAt: string
  updatedAt: string
}

const columns: Column<UserDetails>[] = [
  {
    header: 'User',
    cell: (u) => (
      <>
        <p className="font-medium">
          {u.firstName} {u.lastName}
        </p>
        <p className="text-xs text-ink-subtle">{u.email}</p>
      </>
    ),
  },
  {
    header: 'Roles',
    cell: (u) => (
      <div className="flex flex-wrap gap-1">
        {u.roles.map((role) => (
          <Badge key={role} tone={role === 'Admin' ? 'primary' : 'neutral'}>
            {role}
          </Badge>
        ))}
      </div>
    ),
  },
  {
    header: 'Status',
    cell: (u) => (
      <div className="flex flex-wrap gap-1">
        <ActiveBadge isActive={u.isActive} />
        {u.isLockedOut && <Badge tone="danger">Locked out</Badge>}
      </div>
    ),
    hideOnMobile: true,
  },
  { header: 'Created', cell: (u) => <span className="text-ink-muted">{formatDate(u.createdAt)}</span>, hideOnMobile: true },
]

const roleFilter = {
  param: 'role',
  label: 'Roles',
  options: (['Admin', 'Manager', 'Staff'] as const).map((r) => ({ value: r, label: r })),
}

export function UsersPage() {
  return (
    <ResourceListPage<UserDetails>
      resource="users"
      endpoint="/users"
      description="Everyone with access to AdminFlow, with their roles and account status."
      columns={columns}
      rowKey={(u) => u.id}
      searchPlaceholder="Search name or email"
      filters={[roleFilter, activeFilter]}
      emptyTitle="No users found"
    />
  )
}

export default UsersPage
