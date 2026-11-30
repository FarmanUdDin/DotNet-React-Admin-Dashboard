import { z } from 'zod'

/** Mirrors LoginRequest's server-side limits; the API stays the authority on validation. */
export const loginSchema = z.object({
  email: z.string().trim().min(1, 'Enter your email address.').max(256, 'Email is too long.').pipe(z.email('Enter a valid email address.')),
  password: z.string().min(1, 'Enter your password.').max(128, 'Password is too long.'),
})
