import type { PasswordSetup } from './api'

/** The link to this app's /setup-password page for an invitation (shared with the invited user). */
export function invitationLink(setup: PasswordSetup): string {
  const url = new URL('/setup-password', window.location.origin)
  url.searchParams.set('email', setup.email)
  url.searchParams.set('token', setup.token)
  return url.toString()
}
