/** Address the page posts its signs of life to (ADR 0038). */
export const heartbeatPath = '/api/chat/heartbeat'

/** Whether the page is in front of the person, so that a tab left behind lets its account fall to away. */
export interface PageVisibility {
  isVisible(): boolean
  /** Calls the listener each time the page is shown or hidden, until the returned function is called. */
  onChange(listener: () => void): () => void
}

/** The part of the API client the heartbeat uses. */
export interface HeartbeatApi {
  post<T = void>(path: string, body?: unknown): Promise<T>
}

/** The browser's own visibility of the document. */
export const documentVisibility: PageVisibility = {
  isVisible: () => document.visibilityState === 'visible',
  onChange(listener) {
    document.addEventListener('visibilitychange', listener)
    return () => document.removeEventListener('visibilitychange', listener)
  },
}

/** Wait after a sign of life that was lost, when the server could not say its interval. */
const retryDelay = 60_000

const wait = (milliseconds: number) => new Promise<void>((done) => setTimeout(done, milliseconds))

/**
 * Tells the server the account is here while the page is visible. The server answers with the time to wait before the next
 * sign of life, so that the interval stays a setting of the server.
 */
export class PresenceHeartbeat {
  // Each start or change of visibility begins a new round. A round that sees a newer one stops, so only one ever runs.
  #round = 0
  #unsubscribe: (() => void) | undefined

  constructor(
    private readonly api: HeartbeatApi,
    private readonly visibility: PageVisibility = documentVisibility,
    private readonly delay: (milliseconds: number) => Promise<void> = wait,
  ) {}

  start() {
    this.#unsubscribe?.()
    this.#unsubscribe = this.visibility.onChange(() => void this.#beat())
    void this.#beat()
  }

  stop() {
    this.#round += 1
    this.#unsubscribe?.()
    this.#unsubscribe = undefined
  }

  async #beat(): Promise<void> {
    this.#round += 1
    const round = this.#round
    while (round === this.#round && this.visibility.isVisible()) {
      let interval: number
      try {
        interval = (await this.api.post<{ intervalSeconds: number }>(heartbeatPath)).intervalSeconds * 1000
      } catch (error) {
        // A lost sign of life lets the presence fall to away for a while. The page stays on screen for hours on a desk, so the
        // next one must not wait for it to be hidden and shown again.
        console.warn('The chat presence could not be sent.', error)
        interval = retryDelay
      }

      await this.delay(interval)
    }
  }
}
