import type { FileEntry } from './contracts'
import { contentUrl } from './files'
import { currentLanguage, t } from './i18n.svelte'
import { browserUploader, type Uploader, type UploadResponse } from './upload'
/** Header that carries the anti-forgery token on every request that changes something (ADR 0006). */
export const antiforgeryHeader = 'X-XSRF-TOKEN'

/** Error body of the server, in the RFC 9457 problem details form. */
export interface Problem {
  /** Kind of refusal the interface acts on, such as reauthentication-required. */
  type?: string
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
    /** Seconds the server asks to wait before trying again, from its Retry-After header. */
    readonly retryAfter?: number,
  ) {
    super(problem.detail ?? problem.title ?? t('api.refused', { status }))
    this.name = 'ApiError'
  }
}

/** How an upload runs: replace an existing file, follow the bytes sent, cancel. */
export interface UploadOptions {
  overwrite?: boolean
  onProgress?: (loaded: number, total: number) => void
  signal?: AbortSignal
  share?: string
}

const unauthorized = 401

/** Calls the Tidhold API with the session cookie and the anti-forgery token. */
export class ApiClient {
  #antiforgeryToken = ''

  /** Called when the server answers that nobody is signed in any more. */
  onSignedOut: () => void = () => undefined

  constructor(
    private readonly fetcher: typeof fetch = (input, init) => fetch(input, init),
    private readonly uploader: Uploader = browserUploader(),
  ) {}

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

  put(path: string, body?: unknown): Promise<void> {
    return this.#send<void>('PUT', path, body)
  }

  /** Sends a file to a path of the home, replacing an existing file only when asked. */
  async upload(path: string, body: Blob, options: UploadOptions = {}): Promise<FileEntry> {
    const response = await this.#upload(path, body, options, {})
    return JSON.parse(response.body) as FileEntry
  }

  /** The bytes of a file with the tag of the version read, which the editor sends back when it saves (ADR 0044). */
  async readFile(path: string, share?: string): Promise<{ bytes: ArrayBuffer; etag: string | null }> {
    const response = await this.fetcher(contentUrl(path, share), {
      method: 'GET',
      headers: { 'Accept-Language': currentLanguage() },
      credentials: 'same-origin',
      cache: 'no-store',
    })
    if (!response.ok) {
      throw await this.#refusal(response, response.headers.get('Retry-After'))
    }

    return { bytes: await response.arrayBuffer(), etag: response.headers.get('ETag') }
  }

  /**
   * Replaces a file only if it is still the version whose tag is given, and returns the tag of the new version. A file
   * changed meanwhile is refused with 412.
   */
  async save(path: string, body: Blob, ifMatch: string, share?: string): Promise<string | null> {
    const response = await this.#upload(path, body, { overwrite: true, share }, { 'If-Match': ifMatch })
    return response.etag ?? null
  }

  /** Creates a file that must not exist yet. A file of that name, even one created meanwhile, is refused with 412. */
  async create(path: string, body: Blob, share?: string): Promise<FileEntry> {
    const response = await this.#upload(path, body, { share }, { 'If-None-Match': '*' })
    return JSON.parse(response.body) as FileEntry
  }

  delete(path: string): Promise<void> {
    return this.#send<void>('DELETE', path)
  }

  /** Posts a file as the body of the request, such as a calendar to import, and reads the JSON answer. */
  async postFile<T>(path: string, file: Blob): Promise<T> {
    const response = await this.fetcher(path, {
      method: 'POST',
      headers: {
        Accept: 'application/json',
        'Accept-Language': currentLanguage(),
        'Content-Type': 'application/octet-stream',
        [antiforgeryHeader]: this.#antiforgeryToken,
      },
      body: file,
      credentials: 'same-origin',
      cache: 'no-store',
    })
    if (!response.ok) {
      throw await this.#refusal(response, response.headers.get('Retry-After'))
    }

    return (await response.json()) as T
  }

  async #upload(path: string, body: Blob, options: UploadOptions, conditions: Record<string, string>): Promise<UploadResponse> {
    const overwrite = options.overwrite === true ? '&overwrite=true' : ''
    const response = await this.uploader({
      url: `${contentUrl(path, options.share)}${overwrite}`,
      headers: { Accept: 'application/json', 'Accept-Language': currentLanguage(), [antiforgeryHeader]: this.#antiforgeryToken, ...conditions },
      body,
      onProgress: options.onProgress ?? (() => undefined),
      signal: options.signal,
    })
    if (response.status < 200 || response.status > 299) {
      const answer = new Response(response.body, { status: response.status, headers: { 'Content-Type': 'application/problem+json' } })
      throw await this.#refusal(answer, response.retryAfter)
    }

    return response
  }

  async #refusal(response: Response, retryAfter: string | null | undefined): Promise<ApiError> {
    if (response.status === unauthorized) {
      this.onSignedOut()
    }

    return new ApiError(response.status, await readProblem(response), secondsOf(retryAfter))
  }

  async #send<T>(method: string, path: string, body?: unknown): Promise<T> {
    // The server writes its errors in the language the account chose (ADR 0031).
    const headers: Record<string, string> = { Accept: 'application/json', 'Accept-Language': currentLanguage() }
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
      throw await this.#refusal(response, response.headers.get('Retry-After'))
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
  ['NotAllowedError', 'api.error.passkey-cancelled'],
  ['InvalidStateError', 'api.error.passkey-exists'],
  ['AbortError', 'api.error.upload-cancelled'],
])

/** The sentence the interface shows for a failed call. */
export function describeError(error: unknown): string {
  if (error instanceof DOMException) {
    const key = browserErrors.get(error.name)
    return key === undefined ? error.message : t(key)
  }

  // fetch rejects with a TypeError only when no answer came back: the network or the server is down.
  if (error instanceof TypeError || !(error instanceof Error)) {
    return t('api.error.unreachable')
  }

  if (!(error instanceof ApiError)) {
    return error.message
  }

  const fieldErrors = Object.values(error.problem.errors ?? {}).flat()
  return fieldErrors.length > 0 ? fieldErrors.join(' ') : error.message
}

// Retry-After may also be a date. The server sends seconds, and anything else is left for the caller to treat as a failure.
function secondsOf(retryAfter: string | null | undefined): number | undefined {
  return retryAfter !== null && retryAfter !== undefined && /^\d+$/.test(retryAfter.trim()) ? Number(retryAfter.trim()) : undefined
}

async function readProblem(response: Response): Promise<Problem> {
  const text = await response.text()
  try {
    return text.length === 0 ? {} : (JSON.parse(text) as Problem)
  } catch (error) {
    // A proxy in front of the server may answer an error with an HTML page. The status alone then describes the failure.
    if (error instanceof SyntaxError) {
      return {}
    }

    throw error
  }
}
