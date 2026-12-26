import { describe, expect, it } from 'vitest'
import { canvasDensity, documentErrorKey, opensInTidhold, stepZoom } from './documents'

const computer = { standalone: false, pdfViewer: true, touch: false }

describe('documents', () => {
  it('opensInTidhold_WhenABrowserOnAComputerHasAViewer_LeavesItToTheBrowser', () => {
    expect(opensInTidhold(computer)).toBe(false)
  })

  it.each([
    ['an installed app', { standalone: true }],
    ['a browser without PDF viewer', { pdfViewer: false }],
    ['a phone', { touch: true }],
  ])('opensInTidhold_WhenItIs %s_ShowsTheDocumentItself', (_name, difference) => {
    expect(opensInTidhold({ ...computer, ...difference })).toBe(true)
  })

  it.each([
    [{ status: 401 }, 'document.signed-out'],
    [{ status: 422 }, 'document.failed'],
    [{ status: 503 }, 'document.busy'],
    [{ status: 500 }, 'document.unreadable'],
    [new Error('Invalid PDF structure.'), 'document.unreadable'],
    [null, 'document.unreadable'],
  ])('documentErrorKey_WhenTheErrorIs %o_Returns %s', (error, expected) => {
    expect(documentErrorKey(error)).toBe(expected)
  })

  it('documentErrorKey_WhenTheErrorIsUnknown_ReturnsTheTextOfTheCaller', () => {
    expect(documentErrorKey(new Error('Failed to fetch'), 'document.pages-failed')).toBe('document.pages-failed')
  })

  it('canvasDensity_WhenThePageIsSmall_FollowsTheScreen', () => {
    expect(canvasDensity(375, 530, 3)).toBe(3)
  })

  it('canvasDensity_WhenThePageIsZoomed_StaysUnderTheCanvasLimit', () => {
    const density = canvasDensity(1125, 1590, 3)

    expect(1125 * density * 1590 * density).toBeLessThanOrEqual(8_000_001)
  })

  it.each([
    [1, -1, 1],
    [1, 1, 1.5],
    [3, 1, 3],
  ] as const)('stepZoom_WhenAt%sWithStep%s_Returns%s', (zoom, delta, expected) => {
    expect(stepZoom(zoom, delta)).toBe(expected)
  })
})
