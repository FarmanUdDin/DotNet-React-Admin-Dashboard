import { z } from 'zod'

const optional = (max: number) => z.string().trim().max(max, `Use at most ${max} characters.`)

/** Mirrors SaveCustomerRequest. Email is validated but intentionally not unique. */
export const customerSchema = z.object({
  firstName: z.string().trim().min(1, 'Enter a first name.').max(100, 'Use at most 100 characters.'),
  lastName: z.string().trim().min(1, 'Enter a last name.').max(100, 'Use at most 100 characters.'),
  email: z.string().trim().min(1, 'Enter an email address.').max(256, 'Use at most 256 characters.').pipe(z.email('Enter a valid email address.')),
  phoneNumber: optional(32).regex(/^[+\d\s().-]*$/, 'Use digits, spaces and + ( ) - only.'),
  address: optional(256),
  city: optional(100),
  country: optional(100),
})

export type CustomerFormValues = z.infer<typeof customerSchema>
