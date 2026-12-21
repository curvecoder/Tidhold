import { describe, expect, it } from 'vitest'
import { mediaKind, mediaUrl, readView, stepIndex, swipeStep } from './media'

const types = { '.jpg': 'image/jpeg', '.mp4': 'video/mp4', '.mp3': 'audio/mpeg' }

describe('media', () => {
  it.each([
    ['sea.JPG', 'image'],
    ['film.mp4', 'video'],
    ['song.mp3', 'audio'],
    ['notes.txt', null],
    ['.jpg', null],
  ])('mediaKind_WhenTheNameIs%s_Returns%s', (name, expected) => {
    expect(mediaKind(name, types)).toBe(expected)
  })

  it('mediaUrl_WhenTheFileIsInAShare_NamesTheShare', () => {
    expect(mediaUrl('Trips/a b.jpg', 'f00')).toBe('/api/files/media?path=Trips%2Fa%20b.jpg&share=f00')
  })

  it.each([
    [0, -1, 3, 0],
    [0, 1, 3, 1],
    [2, 1, 3, 2],
  ])('stepIndex_WhenAt%sAndMovingBy%sOf%s_Returns%s', (index, delta, count, expected) => {
    expect(stepIndex(index, delta, count)).toBe(expected)
  })

  it.each([
    [-80, 10, 1],
    [80, -10, -1],
    [-20, 0, 0],
    [-80, 120, 0],
  ])('swipeStep_WhenTheFingerMoves%sBy%s_Returns%s', (dx, dy, expected) => {
    expect(swipeStep(dx, dy)).toBe(expected)
  })

  it.each([
    ['gallery', 'gallery'],
    ['list', 'list'],
    ['grid', 'list'],
    [null, 'list'],
  ])('readView_WhenTheStoredValueIs%s_Returns%s', (stored, expected) => {
    expect(readView(stored)).toBe(expected)
  })
})
