import { describe, expect, it, vi } from 'vitest'
import { ApiClient, ApiError, antiforgeryHeader, describeError } from './api'
import { browserUploader, type UploadRequest } from './upload'

function stateResponse(): Response {
  return new Response(JSON.stringify({ antiforgeryToken: 'token-1', setupRequired: false, user: null }), {
    status: 200,
    headers: { 'Content-Type': 'application/json' },
  })
}

describe('ApiClient.upload', () => {
  it('upload_WhenCalled_PutsTheBodyWithTheTokenAndReportsProgress', async () => {
    const requests: UploadRequest[] = []
    const uploader = vi.fn(async (request: UploadRequest) => {
      requests.push(request)
      request.onProgress(5, 10)
      return { status: 201, body: JSON.stringify({ name: 'a b.txt', isFolder: false, size: 10, modifiedAt: '2026-12-19T10:00:00Z' }) }
    })
    const client = new ApiClient(vi.fn<typeof fetch>().mockResolvedValue(stateResponse()), uploader)
    await client.state()
    const progress: number[] = []

    const entry = await client.upload('Docs/a b.txt', new Blob(['0123456789']), { overwrite: true, onProgress: (loaded) => progress.push(loaded) })

    expect(entry.name).toBe('a b.txt')
    expect(requests[0].url).toBe('/api/files/content?path=Docs%2Fa%20b.txt&overwrite=true')
    expect(requests[0].headers[antiforgeryHeader]).toBe('token-1')
    expect(progress).toEqual([5])
  })

  it('upload_WhenAShareIsGiven_SendsTheFileIntoTheShare', async () => {
    const requests: UploadRequest[] = []
    const uploader = async (request: UploadRequest) => {
      requests.push(request)
      return { status: 201, body: JSON.stringify({ name: 'a.txt', isFolder: false, size: 1, modifiedAt: '2026-12-19T10:00:00Z' }) }
    }
    const client = new ApiClient(vi.fn<typeof fetch>(), uploader)

    await client.upload('a.txt', new Blob(['x']), { share: 'abc' })

    expect(requests[0].url).toBe('/api/files/content?path=a.txt&share=abc')
  })

  it('upload_WhenTheServerRefuses_ThrowsAnApiErrorWithTheProblem', async () => {
    const uploader = async () => ({ status: 409, body: JSON.stringify({ title: 'The name is taken.', detail: 'A file with this name exists already.' }) })
    const client = new ApiClient(vi.fn<typeof fetch>(), uploader)

    const failure = await client.upload('a.txt', new Blob(['x'])).catch((error: unknown) => error)

    expect(failure).toBeInstanceOf(ApiError)
    expect((failure as ApiError).status).toBe(409)
    expect(describeError(failure)).toBe('A file with this name exists already.')
  })
})

/** Stands for XMLHttpRequest: records what is sent and lets the test fire its events. */
class FakeRequest {
  status = 0
  responseText = ''
  readonly responseHeaders = new Map<string, string>()

  getResponseHeader(name: string): string | null {
    return this.responseHeaders.get(name) ?? null
  }
  readonly upload = new EventTarget()
  readonly events = new EventTarget()
  readonly headers: Record<string, string> = {}
  opened = ''
  sent: unknown = null
  aborted = false

  open(method: string, url: string) {
    this.opened = `${method} ${url}`
  }

  setRequestHeader(name: string, value: string) {
    this.headers[name] = value
  }

  send(body: unknown) {
    this.sent = body
  }

  abort() {
    this.aborted = true
    this.events.dispatchEvent(new Event('abort'))
  }

  addEventListener(type: string, listener: EventListener) {
    this.events.addEventListener(type, listener)
  }

  finish(status: number, body: string) {
    this.status = status
    this.responseText = body
    this.events.dispatchEvent(new Event('load'))
  }
}

function progressEvent(loaded: number, total: number): Event {
  return Object.assign(new Event('progress'), { loaded, total, lengthComputable: true })
}

describe('browserUploader', () => {
  it('browserUploader_WhenTheServerSendsATag_ReturnsIt', async () => {
    const fake = new FakeRequest()
    fake.responseHeaders.set('ETag', '"2-3"')
    const upload = browserUploader(() => fake as unknown as XMLHttpRequest)({ url: '/api/files/content?path=a', headers: {}, body: new Blob(['x']), onProgress: () => undefined })

    fake.finish(201, '{}')

    expect((await upload).etag).toBe('"2-3"')
  })

  it('browserUploader_WhenTheRequestCompletes_ReturnsTheStatusAndBody', async () => {
    const fake = new FakeRequest()
    const progress: number[] = []
    const upload = browserUploader(() => fake as unknown as XMLHttpRequest)({
      url: '/api/files/content?path=a',
      headers: { 'X-Test': '1' },
      body: new Blob(['x']),
      onProgress: (loaded) => progress.push(loaded),
    })

    fake.upload.dispatchEvent(progressEvent(1, 1))
    fake.finish(201, '{}')

    await expect(upload).resolves.toEqual({ status: 201, body: '{}', retryAfter: null, etag: null })
    expect(fake.opened).toBe('PUT /api/files/content?path=a')
    expect(fake.headers['X-Test']).toBe('1')
    expect(progress).toEqual([1])
  })

  it('browserUploader_WhenTheNetworkFails_RejectsLikeFetch', async () => {
    const fake = new FakeRequest()
    const upload = browserUploader(() => fake as unknown as XMLHttpRequest)({ url: '/u', headers: {}, body: new Blob([]), onProgress: () => {} })

    fake.events.dispatchEvent(new Event('error'))

    await expect(upload).rejects.toBeInstanceOf(TypeError)
  })

  it('browserUploader_WhenTheSignalAborts_CancelsTheRequest', async () => {
    const fake = new FakeRequest()
    const controller = new AbortController()
    const upload = browserUploader(() => fake as unknown as XMLHttpRequest)({
      url: '/u',
      headers: {},
      body: new Blob([]),
      onProgress: () => {},
      signal: controller.signal,
    })

    controller.abort()

    await expect(upload).rejects.toMatchObject({ name: 'AbortError' })
    expect(fake.aborted).toBe(true)
    expect(describeError(await upload.catch((error: unknown) => error))).toBe('The upload was cancelled.')
  })

  it('browserUploader_WhenTheSignalIsAlreadyAborted_SendsNothing', async () => {
    const fake = new FakeRequest()
    const upload = browserUploader(() => fake as unknown as XMLHttpRequest)({ url: '/u', headers: {}, body: new Blob(['x']), onProgress: () => {}, signal: AbortSignal.abort() })

    await expect(upload).rejects.toMatchObject({ name: 'AbortError' })
    expect(fake.opened).toBe('')
  })
})
