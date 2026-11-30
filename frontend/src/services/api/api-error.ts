import axios, { type AxiosResponse } from 'axios'
import type { ProblemDetails } from '@/types/api'

export type ApiErrorKind =
  | 'validation'
  | 'unauthorized'
  | 'forbidden'
  | 'not-found'
  | 'conflict'
  | 'rate-limited'
  | 'server'
  | 'network'
  | 'cancelled'
  | 'unknown'

/**
 * A normalized API failure. `message` is always safe to show to users: server-side 5xx details
 * and stack traces are never surfaced (the API does not send them either).
 */
export class ApiError extends Error {
  readonly kind: ApiErrorKind
  readonly status: number | null
  readonly code?: string
  readonly traceId?: string
  /** Field errors keyed by camelCase field name (`currentPassword`), ready for react-hook-form. */
  readonly fieldErrors: Partial<Record<string, string[]>>
  readonly retryAfterSeconds?: number

  constructor(init: {
    kind: ApiErrorKind
    message: string
    status?: number | null
    code?: string
    traceId?: string
    fieldErrors?: Partial<Record<string, string[]>>
    retryAfterSeconds?: number
  }) {
    super(init.message)
    this.name = 'ApiError'
    this.kind = init.kind
    this.status = init.status ?? null
    this.code = init.code
    this.traceId = init.traceId
    this.fieldErrors = init.fieldErrors ?? {}
    this.retryAfterSeconds = init.retryAfterSeconds
  }

  /** The first message for a field, if the server reported one. */
  fieldError(field: string): string | undefined {
    return this.fieldErrors[field]?.[0]
  }
}

const defaultMessages: Record<ApiErrorKind, string> = {
  validation: 'Some of the information you entered is not valid.',
  unauthorized: 'Your session has ended. Please sign in again.',
  forbidden: 'You do not have permission to perform this action.',
  'not-found': 'The requested item could not be found.',
  conflict: 'This change conflicts with the current data. Refresh and try again.',
  'rate-limited': 'Too many attempts. Please wait a moment and try again.',
  server: 'Something went wrong on the server. Please try again later.',
  network: 'Cannot reach the AdminFlow server. Check your connection and that the API is running.',
  cancelled: 'The request was cancelled.',
  unknown: 'An unexpected error occurred.',
}

function kindForStatus(status: number): ApiErrorKind {
  if (status === 400 || status === 422) return 'validation'
  if (status === 401) return 'unauthorized'
  if (status === 403) return 'forbidden'
  if (status === 404) return 'not-found'
  if (status === 409) return 'conflict'
  if (status === 429) return 'rate-limited'
  if (status >= 500) return 'server'
  return 'unknown'
}

/** ASP.NET Core reports "Email" or "$.email"; forms use "email". */
function toFieldName(key: string): string {
  const trimmed = key.replace(/^\$\./, '').split('.').pop() ?? key
  return trimmed.charAt(0).toLowerCase() + trimmed.slice(1)
}

function isProblemDetails(data: unknown): data is ProblemDetails {
  return typeof data === 'object' && data !== null && ('title' in data || 'status' in data || 'errors' in data)
}

/** Converts anything thrown by axios (or elsewhere) into an {@link ApiError}. */
export function toApiError(error: unknown): ApiError {
  if (error instanceof ApiError) {
    return error
  }

  if (axios.isCancel(error)) {
    return new ApiError({ kind: 'cancelled', message: defaultMessages.cancelled })
  }

  if (!axios.isAxiosError(error)) {
    return new ApiError({ kind: 'unknown', message: defaultMessages.unknown })
  }

  if (!error.response) {
    return new ApiError({ kind: 'network', message: defaultMessages.network })
  }

  const { status, data, headers } = error.response as AxiosResponse<unknown>
  const kind = kindForStatus(status)
  const problem = isProblemDetails(data) ? data : undefined

  const fieldErrors: Record<string, string[]> = {}
  for (const [key, messages] of Object.entries(problem?.errors ?? {})) {
    fieldErrors[toFieldName(key)] = messages
  }

  const retryAfter = Number(headers['retry-after'] as string | undefined)

  // 5xx bodies are generic by design; never show anything but the friendly default.
  const message = kind === 'server' || !problem?.title ? defaultMessages[kind] : problem.title

  return new ApiError({
    kind,
    status,
    message,
    code: problem?.code,
    traceId: problem?.traceId,
    fieldErrors,
    retryAfterSeconds: Number.isFinite(retryAfter) && retryAfter > 0 ? retryAfter : undefined,
  })
}

/** A short, user-facing message for any error. */
export function errorMessage(error: unknown): string {
  const apiError = toApiError(error)
  if (apiError.kind === 'rate-limited' && apiError.retryAfterSeconds) {
    return `${apiError.message} (retry in ${apiError.retryAfterSeconds}s)`
  }

  return apiError.message
}
