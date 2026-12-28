/** Times a refused thumbnail is asked again, with a longer wait each time. */
const waits = [3_000, 10_000, 30_000]

const busy = [429, 503]
const millisecondsPerSecond = 1000

/** Time to wait before asking a thumbnail again, or null when there is none to have: the file is damaged, or gone. */
export async function thumbnailRetryDelay(url: string, tries: number, request: typeof fetch = fetch): Promise<number | null> {
  const wait = waits.at(tries)
  if (wait === undefined) {
    return null
  }

  try {
    const response = await request(url)
    await response.body?.cancel()
    const asked = Number(response.headers.get('Retry-After') ?? 0) * millisecondsPerSecond
    return response.ok || busy.includes(response.status) ? Math.max(wait, Number.isFinite(asked) ? asked : 0) : null
  } catch (error) {
    if (error instanceof TypeError) {
      // The network is away. The next try tells.
      return wait
    }

    throw error
  }
}
