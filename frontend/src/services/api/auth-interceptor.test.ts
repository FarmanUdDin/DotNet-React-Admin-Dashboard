import { describe, expect, it, vi } from 'vitest'
import { http, HttpResponse } from 'msw'
import { apiClient } from './api-client'
import { refreshSession } from '@/services/auth/session'
import { tokenStore } from '@/services/auth/token-store'
import { api, makeAuthResponse, problem, server } from '@/test/server'

/** A protected endpoint that only accepts the given token. */
function protectedEndpoint(validToken: string, onRequest?: (auth: string | null) => void) {
  return http.get(api('/orders'), ({ request }) => {
    const auth = request.headers.get('Authorization')
    onRequest?.(auth)
    return auth === `Bearer ${validToken}` ? HttpResponse.json({ ok: true }) : problem(401, 'Unauthorized')
  })
}

describe('axios auth interceptors (real apiClient + session)', () => {
  it('attaches the in-memory access token as a Bearer header', async () => {
    const seen = vi.fn()
    tokenStore.set('token-abc')
    server.use(protectedEndpoint('token-abc', seen))

    await apiClient.get('/orders')

    expect(seen).toHaveBeenCalledWith('Bearer token-abc')
  })

  it('does not attach the token to requests marked skipAuth (e.g. login)', async () => {
    const seen = vi.fn()
    tokenStore.set('token-abc')
    server.use(
      http.post(api('/auth/login'), ({ request }) => {
        seen(request.headers.get('Authorization'))
        return HttpResponse.json(makeAuthResponse())
      }),
    )

    await apiClient.post('/auth/login', {}, { skipAuth: true, skipAuthRefresh: true })

    expect(seen).toHaveBeenCalledWith(null)
  })

  it('sends the CSRF header the API requires on refresh', async () => {
    const seen = vi.fn()
    server.use(
      http.post(api('/auth/refresh'), ({ request }) => {
        seen(request.headers.get('X-Requested-With'))
        return HttpResponse.json(makeAuthResponse(['Admin'], 'fresh'))
      }),
    )

    await refreshSession()

    expect(seen).toHaveBeenCalledWith('XMLHttpRequest')
    expect(tokenStore.get()).toBe('fresh')
  })

  it('refreshes once on 401 and retries the original request with the new token', async () => {
    const refreshCalls = vi.fn()
    tokenStore.set('expired')
    server.use(
      protectedEndpoint('fresh'),
      http.post(api('/auth/refresh'), () => {
        refreshCalls()
        return HttpResponse.json(makeAuthResponse(['Admin'], 'fresh'))
      }),
    )

    const response = await apiClient.get<{ ok: boolean }>('/orders')

    expect(response.data.ok).toBe(true)
    expect(refreshCalls).toHaveBeenCalledTimes(1)
    expect(tokenStore.get()).toBe('fresh')
  })

  it('shares a single refresh between concurrent 401 responses', async () => {
    const refreshCalls = vi.fn()
    tokenStore.set('expired')
    server.use(
      protectedEndpoint('fresh'),
      http.post(api('/auth/refresh'), async () => {
        refreshCalls()
        await new Promise((resolve) => setTimeout(resolve, 20))
        return HttpResponse.json(makeAuthResponse(['Admin'], 'fresh'))
      }),
    )

    const results = await Promise.all(Array.from({ length: 5 }, () => apiClient.get('/orders')))

    expect(results.every((r) => r.status === 200)).toBe(true)
    // Presenting the same refresh token twice would be treated as reuse by the API.
    expect(refreshCalls).toHaveBeenCalledTimes(1)
  })

  it('does not loop when the retried request is still unauthorized', async () => {
    const orderCalls = vi.fn()
    const refreshCalls = vi.fn()
    tokenStore.set('expired')
    server.use(
      http.get(api('/orders'), () => {
        orderCalls()
        return problem(401, 'Unauthorized')
      }),
      http.post(api('/auth/refresh'), () => {
        refreshCalls()
        return HttpResponse.json(makeAuthResponse(['Admin'], 'still-rejected'))
      }),
    )

    await expect(apiClient.get('/orders')).rejects.toMatchObject({ response: { status: 401 } })
    expect(orderCalls).toHaveBeenCalledTimes(2)
    expect(refreshCalls).toHaveBeenCalledTimes(1)
  })

  it('never refreshes for auth endpoints (failed login stays a failed login)', async () => {
    const refreshCalls = vi.fn()
    server.use(
      http.post(api('/auth/login'), () => problem(401, 'The email or password is incorrect.')),
      http.post(api('/auth/refresh'), () => {
        refreshCalls()
        return HttpResponse.json(makeAuthResponse())
      }),
    )

    await expect(apiClient.post('/auth/login', {}, { skipAuth: true, skipAuthRefresh: true })).rejects.toBeTruthy()
    expect(refreshCalls).not.toHaveBeenCalled()
  })

  it('passes 403 through without refreshing', async () => {
    const refreshCalls = vi.fn()
    tokenStore.set('valid')
    server.use(
      http.get(api('/users'), () => problem(403, 'Forbidden')),
      http.post(api('/auth/refresh'), () => {
        refreshCalls()
        return HttpResponse.json(makeAuthResponse())
      }),
    )

    await expect(apiClient.get('/users')).rejects.toMatchObject({ response: { status: 403 } })
    expect(refreshCalls).not.toHaveBeenCalled()
  })

  it('clears the token when refreshing fails', async () => {
    tokenStore.set('expired')
    server.use(protectedEndpoint('fresh'))

    await expect(apiClient.get('/orders')).rejects.toMatchObject({ response: { status: 401 } })
    expect(tokenStore.get()).toBeNull()
  })
})
