import type { UseFormRegisterReturn } from 'react-hook-form'
import { cn } from '@/utils/cn'
import { roleNames } from '../schemas'

const descriptions: Record<(typeof roleNames)[number], string> = {
  Admin: 'Full access, including user and role management.',
  Manager: 'Products, categories, customers, orders and reports.',
  Staff: 'Dashboard, customers and the day-to-day order workflow.',
}

interface RoleCheckboxesProps {
  register: UseFormRegisterReturn<'roles'>
  error?: string
  /** Roles that cannot be unchecked (e.g. your own Admin role). */
  locked?: readonly string[]
  lockedReason?: string
}

export function RoleCheckboxes({ register, error, locked = [], lockedReason }: RoleCheckboxesProps) {
  return (
    <fieldset aria-describedby={error ? 'roles-error' : undefined}>
      <legend className="mb-1.5 text-sm font-medium text-ink">Roles</legend>
      <div className="space-y-2">
        {roleNames.map((role) => {
          const isLocked = locked.includes(role)
          return (
            <label
              key={role}
              className={cn(
                'flex cursor-pointer items-start gap-3 rounded-control border border-line px-3 py-2.5 hover:bg-surface-muted has-[:checked]:border-primary-500 has-[:checked]:bg-primary-50',
                isLocked && 'cursor-not-allowed opacity-80',
              )}
            >
              <input type="checkbox" value={role} className="mt-0.5 size-4 accent-primary-600" {...register} disabled={isLocked} />
              <span>
                <span className="block text-sm font-medium text-ink">{role}</span>
                <span className="block text-xs text-ink-subtle">{isLocked && lockedReason ? lockedReason : descriptions[role]}</span>
              </span>
            </label>
          )
        })}
      </div>
      {error && (
        <p id="roles-error" role="alert" className="mt-1.5 text-xs text-danger-700">
          {error}
        </p>
      )}
    </fieldset>
  )
}
