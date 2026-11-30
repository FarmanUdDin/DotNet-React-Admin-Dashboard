import { QueryClient } from '@tanstack/react-query'
import { toApiError } from '@/services/api/api-error'

/**
 * Central TanStack Query configuration.
 * - Data is fresh for 30 s, so navigating between pages does not refetch constantly.
 * - Only network errors and 5xx responses are retried (twice); 4xx are definitive answers.
 * - 401s are handled by the axios refresh interceptor before a query ever sees them.
 * - The cache holds API data only, never tokens. It is cleared on login and logout.
 */
export function createQueryClient(): QueryClient {
  return new QueryClient({
    defaultOptions: {
      queries: {
        staleTime: 30_000,
        gcTime: 5 * 60_000,
        refetchOnWindowFocus: false,
        retry: (failureCount, error) => {
          const kind = toApiError(error).kind
          return failureCount < 2 && (kind === 'network' || kind === 'server')
        },
      },
      mutations: {
        retry: false,
      },
    },
  })
}
