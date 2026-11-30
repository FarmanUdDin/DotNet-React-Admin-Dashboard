import { z } from 'zod'

export const roleNames = ['Admin', 'Manager', 'Staff'] as const

const name = (label: string) => z.string().trim().min(1, `Enter a ${label}.`).max(100, 'Use at most 100 characters.')
const email = z.string().trim().min(1, 'Enter an email address.').max(256, 'Use at most 256 characters.').pipe(z.email('Enter a valid email address.'))

/** UpdateUserRequest */
export const userDetailsSchema = z.object({ firstName: name('first name'), lastName: name('last name'), email })

/** CreateUserRequest: no password; the user sets one through the invitation link. */
export const createUserSchema = userDetailsSchema.extend({
  roles: z.array(z.enum(roleNames)).min(1, 'Choose at least one role.'),
})

/** UpdateUserRolesRequest */
export const rolesSchema = z.object({ roles: z.array(z.enum(roleNames)).min(1, 'Choose at least one role. Deactivate the user to remove all access.') })

export type UserDetailsValues = z.infer<typeof userDetailsSchema>
export type CreateUserValues = z.infer<typeof createUserSchema>
export type RolesValues = z.infer<typeof rolesSchema>
