import axios from 'axios'

declare module 'axios' {
  interface AxiosRequestConfig {
    /** Do not attach the bearer token (public endpoints such as login). */
    skipAuth?: boolean
    /** Never try to refresh the session when this request returns 401 (auth endpoints). */
    skipAuthRefresh?: boolean
    /** Set internally after one refresh-and-retry, which prevents retry loops. */
    authRetried?: boolean
  }
}

/**
 * Same-origin by default (`/api/v1`, proxied by Vite in development). The refresh-token cookie is
 * SameSite=Strict, so the browser only sends it to the site it is on. VITE_ values are public:
 * this is only a URL, never a secret.
 */
export const apiBaseUrl: string = (import.meta.env.VITE_API_BASE_URL as string | undefined) ?? '/api/v1'

/** The single configured axios instance used by every API call. */
export const apiClient = axios.create({
  baseURL: apiBaseUrl,
  timeout: 30_000,
  // Sends the HttpOnly refresh cookie if the API is ever served from a different origin.
  withCredentials: true,
  headers: {
    Accept: 'application/json',
    // Required by the API's CSRF protection on cookie-authenticated endpoints (refresh, logout).
    // A custom header cannot be added by HTML forms or by other sites without a CORS preflight.
    'X-Requested-With': 'XMLHttpRequest',
  },
})
