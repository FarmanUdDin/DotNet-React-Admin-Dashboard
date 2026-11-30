import { AxiosError, AxiosHeaders, type AxiosInstance, type InternalAxiosRequestConfig } from 'axios'

export interface AuthInterceptorOptions {
  getAccessToken: () => string | null
  /** Obtains a new access token. Must be single-flight (one refresh for many callers). */
  refreshAccessToken: () => Promise<string>
  /** Called once refreshing has failed: the session is over. */
  onSessionExpired: () => void
}

/**
 * Adds `Authorization: Bearer <token>` to API requests and, when a request fails with 401 because
 * the access token expired, refreshes the session once and retries the request once.
 *
 * - Auth endpoints (login, refresh, logout) opt out with `skipAuthRefresh`, so a failed login or
 *   refresh never triggers another refresh.
 * - A retried request that fails with 401 again is not retried a second time (no loops).
 * - 403 is passed through untouched: the user is signed in but lacks permission.
 *
 * Returns a function that removes the interceptors.
 */
export function installAuthInterceptors(client: AxiosInstance, options: AuthInterceptorOptions): () => void {
  const requestId = client.interceptors.request.use((config) => {
    if (!config.skipAuth) {
      const token = options.getAccessToken()
      if (token) {
        config.headers.set('Authorization', `Bearer ${token}`)
      }
    }

    return config
  })

  const responseId = client.interceptors.response.use(undefined, async (error: unknown) => {
    if (!(error instanceof AxiosError) || error.response?.status !== 401 || !error.config) {
      throw error
    }

    const config: InternalAxiosRequestConfig = error.config
    if (config.skipAuthRefresh || config.authRetried) {
      throw error
    }

    let token: string
    try {
      token = await options.refreshAccessToken()
    } catch {
      options.onSessionExpired()
      throw error
    }

    const retry: InternalAxiosRequestConfig = {
      ...config,
      authRetried: true,
      headers: AxiosHeaders.from(config.headers).set('Authorization', `Bearer ${token}`),
    }

    return client.request(retry)
  })

  return () => {
    client.interceptors.request.eject(requestId)
    client.interceptors.response.eject(responseId)
  }
}
