/**
 * The access token lives only in this module's memory: never in localStorage, sessionStorage or
 * a readable cookie, so injected scripts on other pages and storage dumps cannot obtain it.
 * A page reload clears it; the session is then restored from the HttpOnly refresh cookie.
 */
let accessToken: string | null = null

export const tokenStore = {
  get: (): string | null => accessToken,
  set: (token: string): void => {
    accessToken = token
  },
  clear: (): void => {
    accessToken = null
  },
}
