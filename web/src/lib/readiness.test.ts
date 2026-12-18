import { describe, expect, it } from 'vitest'
import { fetchReadiness } from './readiness'

const respondWith =
  (status: number): typeof fetch =>
  async () =>
    new Response(null, { status })

describe('fetchReadiness', () => {
  it('fetchReadiness_WhenServerAnswersOk_ReturnsReady', async () => {
    await expect(fetchReadiness(respondWith(200))).resolves.toBe('ready')
  })

  it('fetchReadiness_WhenServerAnswersServiceUnavailable_ReturnsNotReady', async () => {
    await expect(fetchReadiness(respondWith(503))).resolves.toBe('not-ready')
  })

  it('fetchReadiness_WhenNetworkFails_ReturnsUnreachable', async () => {
    const failing: typeof fetch = async () => {
      throw new TypeError('Failed to fetch')
    }

    await expect(fetchReadiness(failing)).resolves.toBe('unreachable')
  })

  it('fetchReadiness_WhenCallIsAborted_RethrowsTheAbort', async () => {
    const aborting: typeof fetch = async () => {
      throw new DOMException('aborted', 'AbortError')
    }

    await expect(fetchReadiness(aborting)).rejects.toThrow('aborted')
  })

  it('fetchReadiness_WhenCalled_QueriesTheReadinessEndpoint', async () => {
    let requested = ''
    const recording: typeof fetch = async (input) => {
      requested = String(input)
      return new Response(null, { status: 200 })
    }

    await fetchReadiness(recording)

    expect(requested).toBe('/health/ready')
  })
})
