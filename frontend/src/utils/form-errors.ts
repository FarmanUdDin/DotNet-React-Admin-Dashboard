import type { FieldValues, Path, UseFormSetError } from 'react-hook-form'
import { toApiError } from '@/services/api/api-error'

/**
 * Puts server validation errors on the matching form fields and returns a message for the
 * form-level alert when the error is not field-specific (409 conflicts, 403, network, …).
 * Field names follow the API's camelCase JSON names, which match the form field names.
 */
export function applyServerErrors<T extends FieldValues>(
  error: unknown,
  setError: UseFormSetError<T>,
  fields: readonly Path<T>[],
  /** Map error codes to fields, e.g. `{ 'product.duplicate_sku': 'sku' }`. */
  codeFields: Partial<Record<string, Path<T>>> = {},
): string | null {
  const apiError = toApiError(error)
  let mapped = false

  for (const field of fields) {
    const message = apiError.fieldError(field)
    if (message) {
      setError(field, { type: 'server', message })
      mapped = true
    }
  }

  const codeField = apiError.code ? codeFields[apiError.code] : undefined
  if (codeField) {
    setError(codeField, { type: 'server', message: apiError.message })
    return null
  }

  return mapped ? null : apiError.message
}
