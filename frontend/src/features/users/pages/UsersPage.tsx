import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { KeyRound, Link2, Pencil, Plus, Power, PowerOff, ShieldCheck } from 'lucide-react'
import { DataTable, type Column } from '@/components/shared/DataTable'
import { PageHeader } from '@/components/shared/PageHeader'
import { RowActions } from '@/components/shared/RowActions'
import { ActiveBadge, Badge } from '@/components/ui/Badge'
import { Button } from '@/components/ui/Button'
import { Card } from '@/components/ui/Card'
import { ConfirmDialog } from '@/components/ui/Dialog'
import { Select } from '@/components/ui/Field'
import { SearchInput } from '@/components/ui/SearchInput'
import { useToast } from '@/components/ui/toast-context'
import { useAuth } from '@/features/auth/hooks/auth-context'
import { useListParams } from '@/hooks/useListParams'
import { errorMessage } from '@/services/api/api-error'
import { formatDate } from '@/utils/format'
import { useCreatePasswordSetup, userQueries, useSetUserStatus, type PasswordSetup, type UserDetails } from '../api'
import { InvitationDialog } from '../components/InvitationDialog'
import { CreateUserDialog, EditUserDialog, RolesDialog } from '../components/UserDialogs'
import { roleNames } from '../schemas'

const filterKeys = ['role', 'isActive'] as const

export function UsersPage() {
  const { user: me } = useAuth()
  const list = useListParams(filterKeys)
  const query = useQuery(userQueries.list(list.apiParams))
  const toast = useToast()
  const setStatus = useSetUserStatus()
  const createSetup = useCreatePasswordSetup()

  const [creating, setCreating] = useState(false)
  const [editing, setEditing] = useState<UserDetails | null>(null)
  const [editingRoles, setEditingRoles] = useState<UserDetails | null>(null)
  const [toggling, setToggling] = useState<UserDetails | null>(null)
  const [invitation, setInvitation] = useState<{ setup: PasswordSetup; created: boolean } | null>(null)

  const columns: Column<UserDetails>[] = [
    {
      id: 'user',
      header: 'User',
      sortKey: 'lastName',
      cell: (u) => (
        <>
          <p className="font-medium">
            {u.firstName} {u.lastName}
            {u.id === me?.id && <span className="ml-1.5 text-xs font-normal text-ink-subtle">(you)</span>}
          </p>
          <p className="text-xs text-ink-subtle">{u.email}</p>
        </>
      ),
    },
    {
      id: 'roles',
      header: 'Roles',
      cell: (u) => (
        <div className="flex flex-wrap gap-1">
          {u.roles.map((role) => (
            <Badge key={role} tone={role === 'Admin' ? 'primary' : 'neutral'}>
              {role === 'Admin' && <ShieldCheck className="size-3" aria-hidden />}
              {role}
            </Badge>
          ))}
        </div>
      ),
    },
    {
      id: 'status',
      header: 'Status',
      cell: (u) => (
        <div className="flex flex-wrap gap-1">
          <ActiveBadge isActive={u.isActive} />
          {u.isLockedOut && <Badge tone="danger">Locked out</Badge>}
        </div>
      ),
      hideOnMobile: true,
    },
    { id: 'created', header: 'Created', sortKey: 'createdAt', cell: (u) => <span className="text-ink-muted">{formatDate(u.createdAt)}</span>, hideOnMobile: true },
  ]

  const confirmToggle = async () => {
    if (!toggling) return
    try {
      await setStatus.mutateAsync({ id: toggling.id, isActive: !toggling.isActive })
      toast.success(toggling.isActive ? 'User deactivated' : 'User activated', toggling.email)
    } catch (error) {
      // e.g. 409 user.last_active_admin: the API protects the last administrator.
      toast.error('The status was not changed', errorMessage(error))
    } finally {
      setToggling(null)
    }
  }

  const newInvitation = async (user: UserDetails) => {
    try {
      setInvitation({ setup: await createSetup.mutateAsync(user.id), created: false })
    } catch (error) {
      toast.error('Could not create an invitation link', errorMessage(error))
    }
  }

  return (
    <>
      <PageHeader
        title="Users"
        description="Who can sign in to AdminFlow, with which roles. New users get an invitation link and choose their own password."
        actions={
          <Button icon={<Plus className="size-4" aria-hidden />} onClick={() => setCreating(true)}>
            New user
          </Button>
        }
      />

      <Card>
        <div className="flex flex-col gap-3 border-b border-line p-4 lg:flex-row lg:items-center">
          <SearchInput value={list.search} onChange={list.setSearch} placeholder="Search name or email" label="Search users" />
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:flex">
            <Select
              aria-label="Role"
              value={list.filters.role}
              onChange={(e) => list.setFilter('role', e.target.value)}
              options={[{ value: '', label: 'All roles' }, ...roleNames.map((r) => ({ value: r, label: r }))]}
              containerClassName="lg:w-40"
            />
            <Select
              aria-label="Status"
              value={list.filters.isActive}
              onChange={(e) => list.setFilter('isActive', e.target.value)}
              options={[
                { value: '', label: 'All statuses' },
                { value: 'true', label: 'Active' },
                { value: 'false', label: 'Inactive' },
              ]}
              containerClassName="lg:w-40"
            />
          </div>
        </div>
        <DataTable
          caption="Users"
          columns={columns}
          query={query}
          rowKey={(u) => u.id}
          sort={{ sortBy: list.sortBy, sortDirection: list.sortDirection, onToggle: list.toggleSort }}
          onPageChange={list.setPage}
          empty={{ title: 'No matching users', description: 'Try a different search or clear the filters.' }}
          rowActions={(u) => (
            <RowActions
              label={`${u.firstName} ${u.lastName}`}
              actions={[
                { label: 'Edit details', icon: <Pencil className="size-4 text-ink-subtle" aria-hidden />, onSelect: () => setEditing(u) },
                { label: 'Change roles', icon: <KeyRound className="size-4 text-ink-subtle" aria-hidden />, onSelect: () => setEditingRoles(u) },
                {
                  label: 'New invitation link',
                  icon: <Link2 className="size-4 text-ink-subtle" aria-hidden />,
                  onSelect: () => void newInvitation(u),
                  visible: u.isActive && u.id !== me?.id,
                },
                {
                  label: u.isActive ? 'Deactivate' : 'Activate',
                  icon: u.isActive ? <PowerOff className="size-4 text-ink-subtle" aria-hidden /> : <Power className="size-4 text-ink-subtle" aria-hidden />,
                  onSelect: () => setToggling(u),
                  // You cannot deactivate yourself (the API refuses too).
                  visible: u.id !== me?.id,
                },
              ]}
            />
          )}
        />
      </Card>

      <CreateUserDialog
        open={creating}
        onClose={() => setCreating(false)}
        onCreated={(created) => {
          setCreating(false)
          setInvitation({ setup: created.passwordSetup, created: true })
        }}
      />
      <EditUserDialog user={editing} onClose={() => setEditing(null)} />
      <RolesDialog user={editingRoles} onClose={() => setEditingRoles(null)} />
      <InvitationDialog setup={invitation?.setup ?? null} created={invitation?.created} onClose={() => setInvitation(null)} />
      <ConfirmDialog
        open={toggling !== null}
        onClose={() => setToggling(null)}
        onConfirm={() => void confirmToggle()}
        pending={setStatus.isPending}
        tone={toggling?.isActive ? 'danger' : 'primary'}
        title={toggling?.isActive ? 'Deactivate user?' : 'Activate user?'}
        confirmLabel={toggling?.isActive ? 'Deactivate' : 'Activate'}
        message={
          toggling?.isActive ? (
            <>
              <strong className="text-ink">{toggling.email}</strong> is signed out everywhere immediately and cannot sign in until reactivated. The last active
              administrator cannot be deactivated.
            </>
          ) : (
            <>
              <strong className="text-ink">{toggling?.email}</strong> will be able to sign in again.
            </>
          )
        }
      />
    </>
  )
}

export default UsersPage
