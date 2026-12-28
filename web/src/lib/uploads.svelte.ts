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

const cancelled = () => new DOMException('The uploads were cancelled.', 'AbortError')

/** Waits a number of milliseconds, or rejects as soon as the signal is aborted. */
export type Wait = (milliseconds: number, signal: AbortSignal) => Promise<void>

export const browserWait: Wait = (milliseconds, signal) =>
  new Promise((resolve, reject) => {
    const timer = setTimeout(resolve, milliseconds)
    signal.addEventListener(
      'abort',
      () => {
        clearTimeout(timer)
        reject(cancelled())
      },
      { once: true },
    )
  })

export type UploadState = 'waiting' | 'sending' | 'sent' | 'taken' | 'failed'

/** What was added at once, with the folders it needs. A class, so that every file of it holds the same one. */
class UploadBatch {
  /**
   * @param ready Settles once the folders exist. Holds why they could not be created.
   * @param createFolders Creates them again.
   */
  constructor(
    public ready: Promise<string | null>,
    private readonly createFolders: () => Promise<string | null>,
  ) {}

  /** Creates the folders again when that failed. */
  repair(): void {
    this.ready = this.ready.then((failure) => (failure === null ? null : this.createFolders()))
  }
}

export interface UploadItem {
  id: number
  file: File
  path: string
  share?: string
  loaded: number
  state: UploadState
  message: string
  controller: AbortController
  batch: UploadBatch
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
  // Where the queue goes on from: it finds the next file without rescanning the whole list. Back to 0 when the list changes.
  #cursor = 0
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

  /** Whether closing the page would cut an upload, a file sent again by the user included. */
  get busy(): boolean {
    return this.running || this.items.some((item) => item.state === 'sending')
  }

  /** The uploads that need the user: the one being sent, and those that failed or whose name is taken. */
  get visible(): UploadItem[] {
    return this.items.filter((item) => item.state === 'sending' || item.state === 'failed' || item.state === 'taken')
  }

  /** Queues the files of a tree below a folder, with the folders they need. Resolves once the queue is empty. */
  add(tree: PickedTree, base: string, share?: string): Promise<void> {
    const createFolders = () => this.#createFolders(base, share, tree.folders)
    const batch = new UploadBatch(createFolders(), createFolders)
    const { ready } = batch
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
        batch,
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
    this.#cursor = 0
    this.pausedFor = null
  }

  retryFailed(): Promise<void> {
    const failed = this.items.filter((entry) => entry.state === 'failed')
    for (const batch of new Set(failed.map((item) => item.batch))) {
      batch.repair()
    }

    for (const item of failed) {
      this.#reset(item)
    }

    this.#cursor = 0
    return this.#drain()
  }

  async replace(item: UploadItem): Promise<void> {
    this.#reset(item)
    // Not left waiting: the queue, if it runs, would send it too.
    item.state = 'sending'
    await this.#send(item, true)
    this.finishedBatches++
  }

  async replaceAll(): Promise<void> {
    const { signal } = this.#stop
    for (const item of this.items.filter((entry) => entry.state === 'taken')) {
      if (signal.aborted) {
        return
      }

      await this.replace(item)
    }
  }

  cancel(item: UploadItem) {
    item.controller.abort()
    if (item.state === 'waiting') {
      this.items = this.items.filter((entry) => entry !== item)
      this.#cursor = 0
    }
  }

  clearFinished() {
    this.items = this.items.filter((item) => item.state === 'waiting' || item.state === 'sending')
    this.#cursor = 0
  }

  #reset(item: UploadItem) {
    item.state = 'waiting'
    item.message = ''
    item.loaded = 0
    item.controller = new AbortController()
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
    let sentAny = false
    // Cancelled files have left the list, so the queue only ever finds files the user still wants, added since or not.
    for (;;) {
      const index = this.items.findIndex((item, position) => position >= this.#cursor && item.state === 'waiting')
      if (index < 0) {
        break
      }

      this.#cursor = index
      await this.#send(this.items[index], false)
      sentAny = true
    }

    if (sentAny) {
      this.finishedBatches++
    }
  }

  async #send(item: UploadItem, overwrite: boolean) {
    const { signal } = item.controller
    const failure = await item.batch.ready
    if (failure !== null) {
      item.state = 'failed'
      item.message = failure
      return
    }

    while (!signal.aborted) {
      item.state = 'sending'
      item.loaded = 0
      try {
        await this.api.upload(item.path, item.file, {
          overwrite,
          share: item.share,
          signal,
          onProgress: (loaded) => (item.loaded = loaded),
        })
        item.state = 'sent'
        return
      } catch (error) {
        if (await this.#pausedByTheLimit(error, signal)) {
          continue
        }

        if (signal.aborted) {
          break
        }

        item.state = error instanceof ApiError && error.status === 409 ? 'taken' : 'failed'
        item.message = describeError(error)
        return
      }
    }

    item.state = 'failed'
    item.message = describeError(cancelled())
  }

  async #createFolders(base: string, share: string | undefined, paths: string[]): Promise<string | null> {
    // Read before the wait: folders queued before a cancellation belong to what it cancels.
    const { signal } = this.#stop
    await this.#folders
    for (const path of paths) {
      for (;;) {
        if (signal.aborted) {
          return describeError(cancelled())
        }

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
    } catch (failure) {
      if (failure instanceof DOMException && failure.name === 'AbortError') {
        return false
      }

      throw failure
    } finally {
      this.pausedFor = null
    }
  }
}
