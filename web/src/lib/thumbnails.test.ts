import { describe, expect, it } from 'vitest'
import { thumbnailRetryDelay } from './thumbnails'

const answering = (status: number, headers: Record<string, string> = {}) => () => Promise.resolve(new Response(null, { status, headers }))

describe('thumbnailRetryDelay', () => {
  it.each([
    [503, {}, 0, 3_000],
    [429, { 'Retry-After': '20' }, 0, 20_000],
    [503, {}, 2, 30_000],
    [503, {}, 3, null],
    [415, {}, 0, null],
    [404, {}, 0, null],
  ])('thumbnailRetryDelay_WhenTheServerAnswers%i_WaitsOrGivesUp', async (status, headers, tries, expected) => {
    expect(await thumbnailRetryDelay('/thumbnail', tries, answering(status, headers as Record<string, string>))).toBe(expected)
  })

  it('thumbnailRetryDelay_WhenTheNetworkIsAway_TriesAgain', async () => {
    expect(await thumbnailRetryDelay('/thumbnail', 0, () => Promise.reject(new TypeError('offline')))).toBe(3_000)
  })
})
