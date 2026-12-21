import { ApiError, describeError } from './api'
import { joinPath, spaceQuery } from './files'
import type { PickedTree } from './folders'

/** What the queue needs from the API client. */
export interface UploadApi {
  upload(
    path: string,
    body: Blob,
    options: { overwrite?: boolean; share?: string; signal?: AbortSignal; onProgress?: (loaded: number) => void },
  ): Promise<unknown>
  post(path: string, body?: unknown): Promise<unknown>
}

/** Waits a number of milliseconds, or rejects as soon as the signal is aborted. */
export type Wait = (milliseconds: number, signal: AbortSignal) => Promise<void>

export const browserWait: Wait = (milliseconds, signal) =>
  new Promise((resolve, reject) => {
    const timer = setTimeout(resolve, milliseconds)
    signal.addEventListener(
      'abort',
      () => {
        clearTimeout(timer)
        reject(new DOMException('The uploads were cancelled.', 'AbortError'))
      },
      { once: true },
    )
  })

export type UploadState = 'waiting' | 'sending' | 'sent' | 'taken' | 'failed'

export interface UploadItem {
  id: number
  file: File
  path: string
  share?: string
  loaded: number
  state: UploadState
  message: string
  controller: AbortController
  /** Settles once the folders of the upload exist. Holds why they could not be created. */
  ready: Promise<string | null>
}

const millisecondsPerSecond = 1000

/**
 * The uploads of the session, kept by the application rather than a screen, so they go on and stay visible while the user
 * moves between pages. Files go one after another. When the server's request limit answers 429, the queue waits the time
 * the server names and sends the same file again, instead of failing every file left.
 */
export class Uploads {
  items = $state<UploadItem[]>([])
  /** Seconds the queue waits for the server's request limit, or null when it does not wait. */
  pausedFor = $state<number | null>(null)
  /** Counts the batches sent to the end, so that a screen reloads its listing once per batch rather than once per file. */
  finishedBatches = $state(0)
  running = $state(false)

  #draining: Promise<void> | null = null
  #nextId = 0
  #folders: Promise<unknown> = Promise.resolve()
  #stop = new AbortController()

  constructor(
    private readonly api: UploadApi,
    private readonly wait: Wait = browserWait,
  ) {}

  get summary() {
    let sent = 0
    let failed = 0
    let taken = 0
    let waiting = 0
    let bytes = 0
    let loaded = 0
    for (const item of this.items) {
      bytes += item.file.size
      loaded += item.state === 'sent' ? item.file.size : item.loaded
      if (item.state === 'sent') sent++
      else if (item.state === 'failed') failed++
      else if (item.state === 'taken') taken++
      else waiting++
    }

    return { total: this.items.length, sent, failed, taken, waiting, bytes, loaded }
  }

  /** The uploads that need the user: the one being sent, and those that failed or whose name is taken. */
  get visible(): UploadItem[] {
    return this.items.filter((item) => item.state === 'sending' || item.state === 'failed' || item.state === 'taken')
  }

  /** Queues the files of a tree below a folder, with the folders they need. Resolves once the queue is empty. */
  add(tree: PickedTree, base: string, share?: string): Promise<void> {
    const ready = this.#createFolders(base, share, tree.folders)
    this.#folders = ready
    for (const picked of tree.files) {
      this.items.push({
        id: this.#nextId++,
        file: picked.file,
        path: joinPath(base, picked.path),
        share,
        loaded: 0,
        state: 'waiting',
        message: '',
        controller: new AbortController(),
        ready,
      })
    }

    if (tree.files.length === 0) {
      return ready.then(() => {
        this.finishedBatches++
      })
    }

    return this.#drain()
  }

  /** Stops the upload in progress and drops every upload not sent yet. Sent files stay on the server. */
  cancelAll() {
    this.#stop.abort()
    this.#stop = new AbortController()
    for (const item of this.items) {
      item.controller.abort()
    }

    this.items = this.items.filter((item) => item.state === 'sent')
    this.pausedFor = null
  }

  retryFailed(): Promise<void> {
    for (const item of this.items.filter((entry) => entry.state === 'failed')) {
      this.#reset(item)
    }

    return this.#drain()
  }

  async replace(item: UploadItem): Promise<void> {
    this.#reset(item)
    await this.#send(item, true, this.#stop.signal)
    this.finishedBatches++
  }

  async replaceAll(): Promise<void> {
    for (const item of this.items.filter((entry) => entry.state === 'taken')) {
      await this.replace(item)
    }
  }

  cancel(item: UploadItem) {
    item.controller.abort()
    if (item.state === 'waiting') {
      this.items = this.items.filter((entry) => entry !== item)
    }
  }

  clearFinished() {
    this.items = this.items.filter((item) => item.state === 'waiting' || item.state === 'sending')
  }

  #reset(item: UploadItem) {
    item.state = 'waiting'
    item.message = ''
    item.loaded = 0
    item.controller = new AbortController()
    item.ready = Promise.resolve(null)
  }

  #drain(): Promise<void> {
    if (this.#draining === null) {
      this.running = true
      this.#draining = this.#run().finally(() => {
        this.#draining = null
        this.running = false
      })
    }

    return this.#draining
  }

  async #run() {
    const signal = this.#stop.signal
    let sentAny = false
    // Items are only appended while the queue runs, so a cursor finds the next one without rescanning the whole list.
    let index = 0
    while (!signal.aborted) {
      index = this.items.findIndex((item, position) => position >= index && item.state === 'waiting')
      if (index < 0) {
        break
      }

      await this.#send(this.items[index], false, signal)
      sentAny = true
    }

    if (sentAny && !signal.aborted) {
      this.finishedBatches++
    }
  }

  async #send(item: UploadItem, overwrite: boolean, signal: AbortSignal) {
    const failure = await item.ready
    if (failure !== null) {
      item.state = 'failed'
      item.message = failure
      return
    }

    item.state = 'sending'
    while (!signal.aborted) {
      item.loaded = 0
      try {
        await this.api.upload(item.path, item.file, {
          overwrite,
          share: item.share,
          signal: item.controller.signal,
          onProgress: (loaded) => (item.loaded = loaded),
        })
        item.state = 'sent'
        return
      } catch (error) {
        if (await this.#pausedByTheLimit(error, signal)) {
          continue
        }

        item.state = error instanceof ApiError && error.status === 409 ? 'taken' : 'failed'
        item.message = describeError(error)
        return
      }
    }
  }

  async #createFolders(base: string, share: string | undefined, paths: string[]): Promise<string | null> {
    await this.#folders
    const signal = this.#stop.signal
    for (const path of paths) {
      for (;;) {
        try {
          await this.api.post(`/api/files/folders${spaceQuery(share, '?')}`, { path: joinPath(base, path), keepExisting: true })
          break
        } catch (error) {
          if (!(await this.#pausedByTheLimit(error, signal))) {
            return describeError(error)
          }
        }
      }
    }

    return null
  }

  // Waits when the server refused for its request limit and named how long, and false when the error is another failure or
  // the uploads were cancelled during the wait.
  async #pausedByTheLimit(error: unknown, signal: AbortSignal): Promise<boolean> {
    if (!(error instanceof ApiError) || error.status !== 429 || error.retryAfter === undefined || signal.aborted) {
      return false
    }

    this.pausedFor = error.retryAfter
    try {
      await this.wait(error.retryAfter * millisecondsPerSecond, signal)
      return !signal.aborted
    } catch (cancelled) {
      if (cancelled instanceof DOMException && cancelled.name === 'AbortError') {
        return false
      }

      throw cancelled
    } finally {
      this.pausedFor = null
    }
  }
}
