import { z } from 'zod'

const twoDecimals = (value: number) => Math.round(value * 100) === Number((value * 100).toFixed(6))

/**
 * Mirrors CreateProductRequest / UpdateProductRequest: name 1–200, SKU 1–64 (letters, digits,
 * . _ -), description ≤ 2000, non-negative price with at most two decimals, opening stock
 * 0–1,000,000. The API re-validates and enforces SKU uniqueness.
 */
export const productSchema = z.object({
  name: z.string().trim().min(1, 'Enter a product name.').max(200, 'Use at most 200 characters.'),
  sku: z
    .string()
    .trim()
    .min(1, 'Enter a SKU.')
    .max(64, 'Use at most 64 characters.')
    .regex(/^[A-Za-z0-9][A-Za-z0-9._-]*$/, "Use letters, digits, '.', '_' or '-'."),
  categoryId: z.string().min(1, 'Choose a category.'),
  price: z
    .number({ error: 'Enter a price.' })
    .min(0, 'The price cannot be negative.')
    .max(999_999_999.99, 'Use at most 999,999,999.99.')
    .refine(twoDecimals, 'Use at most two decimal places.'),
  initialStock: z
    .number({ error: 'Enter the opening stock.' })
    .int('Stock must be a whole number.')
    .min(0, 'Stock cannot be negative.')
    .max(1_000_000, 'Use at most 1,000,000.'),
  description: z.string().trim().max(2000, 'Use at most 2000 characters.'),
})

export type ProductFormValues = z.infer<typeof productSchema>

export const stockAdjustmentSchema = z.object({
  direction: z.enum(['add', 'remove']),
  quantity: z
    .number({ error: 'Enter a quantity.' })
    .int('Use a whole number.')
    .min(1, 'Enter at least 1.')
    .max(1_000_000, 'Use at most 1,000,000.'),
})

export type StockAdjustmentValues = z.infer<typeof stockAdjustmentSchema>
