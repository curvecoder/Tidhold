import { describe, expect, it } from 'vitest'
import { canMoveInto, canOpenWhileMoving } from './folderpicker'

describe('canMoveInto', () => {
  it.each([
    ['Photos', { path: 'notes.txt', isFolder: false }, true],
    ['', { path: 'notes.txt', isFolder: false }, false],
    ['Photos', { path: 'Photos/beach.jpg', isFolder: false }, false],
    ['', { path: 'Photos/beach.jpg', isFolder: false }, true],
    ['Photos', { path: 'Photos', isFolder: true }, false],
    ['Photos/2026', { path: 'Photos', isFolder: true }, false],
    ['Photos 2026', { path: 'Photos', isFolder: true }, true],
  ])('canMoveInto_WhenTheTargetIs%sForTheItem_ReturnsTheExpectedAnswer', (target, item, expected) => {
    expect(canMoveInto(target, item)).toBe(expected)
  })
})

describe('canOpenWhileMoving', () => {
  it('canOpenWhileMoving_WhenTheFolderIsTheMovedOne_ReturnsFalse', () => {
    expect(canOpenWhileMoving('Docs/Old', { path: 'Docs/Old', isFolder: true })).toBe(false)
  })

  it('canOpenWhileMoving_WhenTheFolderIsAnotherOne_ReturnsTrue', () => {
    expect(canOpenWhileMoving('Docs/Older', { path: 'Docs/Old', isFolder: true })).toBe(true)
  })
})
