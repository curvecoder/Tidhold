/** What an upload sends. */
export interface UploadRequest {
  url: string
  headers: Record<string, string>
  body: Blob
  onProgress: (loaded: number, total: number) => void
  signal?: AbortSignal
}

/** What the server answered. */
export interface UploadResponse {
  status: number
  body: string
  /** The Retry-After header, when the server sent one. */
  retryAfter?: string | null
  /** The tag of the file written, which the editor sends back with its next save. */
  etag?: string | null
}

export type Uploader = (request: UploadRequest) => Promise<UploadResponse>

/**
 * Sends an upload with XMLHttpRequest, the only browser API that reports how much of a request body has been sent. Fails the
 * way fetch does: a TypeError when no answer comes back, an AbortError when the signal cancels it.
 */
export function browserUploader(create: () => XMLHttpRequest = () => new XMLHttpRequest()): Uploader {
  return (request) =>
    new Promise<UploadResponse>((resolve, reject) => {
      // An aborted signal raises no event any more: without this check the file would be sent.
      if (request.signal?.aborted === true) {
        reject(new DOMException('The upload was cancelled.', 'AbortError'))
        return
      }

      const xhr = create()
      xhr.open('PUT', request.url)
      for (const [name, value] of Object.entries(request.headers)) {
        xhr.setRequestHeader(name, value)
      }

      xhr.upload.addEventListener('progress', (event) => request.onProgress(event.loaded, event.total))
      xhr.addEventListener('load', () => resolve({ status: xhr.status, body: xhr.responseText, retryAfter: xhr.getResponseHeader('Retry-After'), etag: xhr.getResponseHeader('ETag') }))
      xhr.addEventListener('error', () => reject(new TypeError('The server cannot be reached.')))
      xhr.addEventListener('abort', () => reject(new DOMException('The upload was cancelled.', 'AbortError')))
      request.signal?.addEventListener('abort', () => xhr.abort(), { once: true })
      xhr.send(request.body)
    })
}
