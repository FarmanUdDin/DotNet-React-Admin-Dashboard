import { z } from 'zod'

/** Mirrors LoginRequest's server-side limits; the API stays the authority on validation. */
export const loginSchema = z.object({
  email: z.string().trim().min(1, 'Enter your email address.').max(256, 'Email is too long.').pipe(z.email('Enter a valid email address.')),
  password: z.string().min(1, 'Enter your password.').max(128, 'Password is too long.'),
})

/** The Identity password policy (8+ characters, upper, lower, digit, symbol); the API re-validates. */
export const passwordPolicy = z
  .string()
  .min(8, 'Use at least 8 characters.')
  .max(128, 'Use at most 128 characters.')
  .regex(/[a-z]/, 'Add a lowercase letter.')
  .regex(/[A-Z]/, 'Add an uppercase letter.')
  .regex(/\d/, 'Add a digit.')
  .regex(/[^a-zA-Z0-9]/, 'Add a symbol, for example ! or #.')

/** SetupPasswordRequest: redeems an administrator invitation. */
export const setupPasswordSchema = z
  .object({
    email: z.string().trim().min(1, 'Enter your email address.').max(256, 'Email is too long.').pipe(z.email('Enter a valid email address.')),
    token: z.string().trim().min(1, 'Paste the setup code from your invitation.').max(2048, 'The setup code is too long.'),
    newPassword: passwordPolicy,
    confirmNewPassword: z.string().min(1, 'Confirm your new password.'),
  })
  .refine((v) => v.newPassword === v.confirmNewPassword, { path: ['confirmNewPassword'], error: 'The passwords do not match.' })
