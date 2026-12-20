import { describe, expect, it, vi } from 'vitest'
import { ApiError } from './api'
import type { PickedTree } from './folders'
import { Uploads, type UploadApi } from './uploads.svelte'

function tree(...names: string[]): PickedTree {
  return { files: names.map((name) => ({ file: new File(['abc'], name), path: name })), folders: [] }
}

function scriptedApi(answers: Record<string, (() => Promise<unknown>)[]> = {}) {
  const sent: string[] = []
  const api: UploadApi = {
    upload: vi.fn((path: string) => {
      sent.push(path)
      const next = answers[path]?.shift()
      return next === undefined ? Promise.resolve({}) : next()
    }),
    post: vi.fn(() => Promise.resolve(undefined)),
  }
  return { api, sent }
}

const noWait = () => Promise.resolve()

describe('Uploads', () => {
  it('add_WhenFilesAreAdded_SendsThemInOrderAndCountsThem', async () => {
    const { api, sent } = scriptedApi()
    const uploads = new Uploads(api, noWait)

    await uploads.add(tree('a.txt', 'b.txt'), 'docs')

    expect(sent).toEqual(['docs/a.txt', 'docs/b.txt'])
    expect(uploads.summary).toMatchObject({ total: 2, sent: 2, failed: 0, waiting: 0 })
  })

  it('add_WhenTheBatchIsSent_SignalsOneFinishedBatch', async () => {
    const { api } = scriptedApi()
    const uploads = new Uploads(api, noWait)

    await uploads.add(tree('a.txt', 'b.txt', 'c.txt'), '')

    expect(uploads.finishedBatches).toBe(1)
  })

  it('add_WhenTheServerAnswers429_WaitsRetryAfterThenSendsTheSameFileAgain', async () => {
    const { api, sent } = scriptedApi({ 'a.txt': [() => Promise.reject(new ApiError(429, {}, 42))] })
    const waits: number[] = []
    const uploads = new Uploads(api, (milliseconds) => {
      waits.push(milliseconds)
      return Promise.resolve()
    })

    await uploads.add(tree('a.txt'), '')

    expect(waits).toEqual([42_000])
    expect(sent).toEqual(['a.txt', 'a.txt'])
    expect(uploads.summary).toMatchObject({ sent: 1, failed: 0 })
  })

  it('add_WhenA429HasNoRetryAfter_MarksTheFileFailed', async () => {
    const { api } = scriptedApi({ 'a.txt': [() => Promise.reject(new ApiError(429, {}))] })
    const uploads = new Uploads(api, noWait)

    await uploads.add(tree('a.txt'), '')

    expect(uploads.summary).toMatchObject({ sent: 0, failed: 1 })
  })

  it('add_WhenANameIsTaken_KeepsItForReplace', async () => {
    const { api } = scriptedApi({ 'a.txt': [() => Promise.reject(new ApiError(409, { detail: 'taken' }))] })
    const uploads = new Uploads(api, noWait)

    await uploads.add(tree('a.txt'), '')
    await uploads.replaceAll()

    expect(uploads.summary).toMatchObject({ sent: 1, taken: 0 })
    expect(api.upload).toHaveBeenLastCalledWith('a.txt', expect.any(File), expect.objectContaining({ overwrite: true }))
  })

  it('cancelAll_WhileFilesWait_StopsTheCurrentOneAndDropsTheRest', async () => {
    let release: () => void = () => undefined
    const { api, sent } = scriptedApi({
      'a.txt': [() => new Promise((_, reject) => (release = () => reject(new DOMException('cancelled', 'AbortError'))))],
    })
    const uploads = new Uploads(api, noWait)
    const running = uploads.add(tree('a.txt', 'b.txt', 'c.txt'), '')

    await vi.waitFor(() => expect(sent).toEqual(['a.txt']))
    uploads.cancelAll()
    release()
    await running

    expect(sent).toEqual(['a.txt'])
    expect(uploads.items).toHaveLength(0)
  })

  it('cancelAll_DuringAPauseForTheRequestLimit_SendsNothingMore', async () => {
    const { api, sent } = scriptedApi({ 'a.txt': [() => Promise.reject(new ApiError(429, {}, 60))] })
    let uploads: Uploads | undefined
    uploads = new Uploads(api, (_, signal) => {
      uploads?.cancelAll()
      return signal.aborted ? Promise.reject(new DOMException('cancelled', 'AbortError')) : Promise.resolve()
    })

    await uploads.add(tree('a.txt', 'b.txt'), '')

    expect(sent).toEqual(['a.txt'])
    expect(uploads.items).toHaveLength(0)
  })

  it('retryFailed_WhenFilesFailed_SendsThemAgain', async () => {
    const { api, sent } = scriptedApi({ 'a.txt': [() => Promise.reject(new TypeError('The server cannot be reached.'))] })
    const uploads = new Uploads(api, noWait)
    await uploads.add(tree('a.txt', 'b.txt'), '')

    await uploads.retryFailed()

    expect(sent).toEqual(['a.txt', 'b.txt', 'a.txt'])
    expect(uploads.summary).toMatchObject({ sent: 2, failed: 0 })
  })

  it('visible_WhenManyFilesAreSent_ListsOnlyTheOnesThatNeedAttention', async () => {
    const { api } = scriptedApi({ 'b.txt': [() => Promise.reject(new TypeError('The server cannot be reached.'))] })
    const uploads = new Uploads(api, noWait)

    await uploads.add(tree('a.txt', 'b.txt', 'c.txt'), '')

    expect(uploads.visible.map((item) => item.path)).toEqual(['b.txt'])
  })

  it('add_WhenFoldersHitTheRequestLimit_CreatesThemAfterThePause', async () => {
    const { api } = scriptedApi()
    let refusals = 1
    api.post = vi.fn(() => (refusals-- > 0 ? Promise.reject(new ApiError(429, {}, 1)) : Promise.resolve(undefined)))
    const uploads = new Uploads(api, noWait)

    await uploads.add({ files: [{ file: new File(['x'], 'a.txt'), path: 'sub/a.txt' }], folders: ['sub'] }, '')

    expect(api.post).toHaveBeenCalledTimes(2)
    expect(uploads.summary).toMatchObject({ sent: 1, failed: 0 })
  })
})
