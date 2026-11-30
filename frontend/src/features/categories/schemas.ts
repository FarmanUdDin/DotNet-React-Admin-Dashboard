import { z } from 'zod'

/** SaveCategoryRequest limits: name 1–100, description ≤ 500. The API also enforces unique names. */
export const categorySchema = z.object({
  name: z.string().trim().min(1, 'Enter a category name.').max(100, 'Use at most 100 characters.'),
  description: z.string().trim().max(500, 'Use at most 500 characters.'),
})

export type CategoryFormValues = z.infer<typeof categorySchema>
