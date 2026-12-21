/** State of the server as the interface shows it. */
export type Readiness = 'ready' | 'not-ready' | 'unreachable'

const readinessEndpoint = '/health/ready'

/**
 * Asks the server whether it can serve requests.
 * An aborted call is rethrown so the caller that cancelled it stops waiting for a state.
 */
export async function fetchReadiness(
  fetcher: typeof fetch = fetch,
  signal?: AbortSignal,
): Promise<Readiness> {
  try {
    const response = await fetcher(readinessEndpoint, { signal, cache: 'no-store' })
    return response.ok ? 'ready' : 'not-ready'
  } catch (error) {
    if (error instanceof DOMException && error.name === 'AbortError') {
      throw error
    }

    // fetch rejects only when the server cannot be reached. The interface reports it instead of failing.
    return 'unreachable'
  }
}
