import { describe, expect, it } from 'vitest'
import { http, HttpResponse } from 'msw'
import axios from 'axios'
import { api, problem, server } from '@/test/server'
import { ApiError, errorMessage, toApiError } from './api-error'

const client = axios.create({ baseURL: '/api/v1' })

async function failWith(handler: Parameters<typeof server.use>[0]): Promise<ApiError> {
  server.use(handler)
  try {
    await client.get('/thing')
  } catch (error) {
    return toApiError(error)
  }

  throw new Error('Expected the request to fail.')
}

describe('toApiError', () => {
  it('maps validation ProblemDetails to camelCase field errors', async () => {
    const error = await failWith(
      http.get(api('/thing'), () =>
        problem(400, 'One or more validation errors occurred.', {
          errors: { CurrentPassword: ['The current password is incorrect.'], '$.email': ['Invalid JSON.'] },
          code: 'auth.incorrect_password',
        }),
      ),
    )

    expect(error.kind).toBe('validation')
    expect(error.status).toBe(400)
    expect(error.code).toBe('auth.incorrect_password')
    expect(error.fieldError('currentPassword')).toBe('The current password is incorrect.')
    expect(error.fieldError('email')).toBe('Invalid JSON.')
  })

  it.each([
    [401, 'unauthorized'],
    [403, 'forbidden'],
    [404, 'not-found'],
    [409, 'conflict'],
  ] as const)('classifies %i as %s and keeps the safe server title', async (status, kind) => {
    const error = await failWith(http.get(api('/thing'), () => problem(status, `Title for ${status}`)))

    expect(error.kind).toBe(kind)
    expect(error.message).toBe(`Title for ${status}`)
  })

  it('never shows server-side details for 5xx responses', async () => {
    const error = await failWith(http.get(api('/thing'), () => problem(500, 'NullReferenceException at Foo.Bar()')))

    expect(error.kind).toBe('server')
    expect(error.message).not.toContain('NullReferenceException')
    expect(error.message).toMatch(/something went wrong/i)
  })

  it('reads Retry-After for rate limiting', async () => {
    const error = await failWith(
      http.get(api('/thing'), () =>
        HttpResponse.json({ title: 'Too many requests. Please wait before trying again.', status: 429 }, { status: 429, headers: { 'Retry-After': '42' } }),
      ),
    )

    expect(error.kind).toBe('rate-limited')
    expect(error.retryAfterSeconds).toBe(42)
    expect(errorMessage(error)).toContain('retry in 42s')
  })

  it('reports network failures without a status', async () => {
    const error = await failWith(http.get(api('/thing'), () => HttpResponse.error()))

    expect(error.kind).toBe('network')
    expect(error.status).toBeNull()
    expect(error.message).toMatch(/cannot reach/i)
  })

  it('handles non-axios errors', () => {
    expect(toApiError(new Error('boom')).kind).toBe('unknown')
  })
})
