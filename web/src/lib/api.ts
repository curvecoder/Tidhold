/** Header that carries the anti-forgery token on every request that changes something (ADR 0006). */
export const antiforgeryHeader = 'X-XSRF-TOKEN'

/** Error body of the server, in the RFC 9457 problem details form. */
export interface Problem {
  status?: number
  title?: string
  detail?: string
  errors?: Record<string, string[]>
}

/** A request the server answered with an error status. */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly problem: Problem,
  ) {
    super(problem.detail ?? problem.title ?? `The server refused the request (${status}).`)
    this.name = 'ApiError'
  }
}

/** Calls the Tidhold API with the session cookie and the anti-forgery token. */
export class ApiClient {
  #antiforgeryToken = ''

  constructor(private readonly fetcher: typeof fetch = (input, init) => fetch(input, init)) {}

  /**
   * Reads the sign-in state and keeps its anti-forgery token. The token belongs to the signed-in user, so the state is read
   * again after every sign-in and sign-out.
   */
  async state<T extends { antiforgeryToken: string }>(): Promise<T> {
    const state = await this.get<T>('/api/auth/state')
    this.#antiforgeryToken = state.antiforgeryToken
    return state
  }

  get<T>(path: string): Promise<T> {
    return this.#send<T>('GET', path)
  }

  post<T = void>(path: string, body?: unknown): Promise<T> {
    return this.#send<T>('POST', path, body)
  }

  put(path: string): Promise<void> {
    return this.#send<void>('PUT', path)
  }

  delete(path: string): Promise<void> {
    return this.#send<void>('DELETE', path)
  }

  async #send<T>(method: string, path: string, body?: unknown): Promise<T> {
    const headers: Record<string, string> = { Accept: 'application/json' }
    if (method !== 'GET') {
      headers[antiforgeryHeader] = this.#antiforgeryToken
    }

    if (body !== undefined) {
      headers['Content-Type'] = 'application/json'
    }

    const response = await this.fetcher(path, {
      method,
      headers,
      body: body === undefined ? undefined : JSON.stringify(body),
      credentials: 'same-origin',
      cache: 'no-store',
    })
    if (!response.ok) {
      throw new ApiError(response.status, await readProblem(response))
    }

    const text = await response.text()
    return (text.length === 0 ? undefined : JSON.parse(text)) as T
  }
}

/** An API path whose segments are encoded, so that no value can change which endpoint a request reaches. */
export function apiPath(...segments: string[]): string {
  return `/api/${segments.map(encodeURIComponent).join('/')}`
}

// Errors the browser raises during a WebAuthn prompt, in the words a user can act on.
const browserErrors = new Map<string, string>([
  ['NotAllowedError', 'The passkey request was cancelled or timed out.'],
  ['InvalidStateError', 'This authenticator already holds a passkey for this account.'],
])

/** The sentence the interface shows for a failed call. */
export function describeError(error: unknown): string {
  if (error instanceof DOMException) {
    return browserErrors.get(error.name) ?? error.message
  }

  // fetch rejects with a TypeError only when no answer came back: the network or the server is down.
  if (error instanceof TypeError || !(error instanceof Error)) {
    return 'The server cannot be reached. Check your connection and try again.'
  }

  if (!(error instanceof ApiError)) {
    return error.message
  }

  const fieldErrors = Object.values(error.problem.errors ?? {}).flat()
  return fieldErrors.length > 0 ? fieldErrors.join(' ') : error.message
}

async function readProblem(response: Response): Promise<Problem> {
  const text = await response.text()
  try {
    return text.length === 0 ? {} : (JSON.parse(text) as Problem)
  } catch (error) {
    // A proxy in front of the server may answer an error with an HTML page; the status alone then describes the failure.
    if (error instanceof SyntaxError) {
      return {}
    }

    throw error
  }
}
