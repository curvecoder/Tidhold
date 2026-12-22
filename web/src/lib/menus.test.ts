import { describe, expect, it } from 'vitest'
import { menuIndexAfter, trapIndexAfter } from './menus'

describe('menuIndexAfter', () => {
  it.each([
    ['ArrowDown', 0, 1],
    ['ArrowDown', 2, 0],
    ['ArrowUp', 0, 2],
    ['ArrowUp', 2, 1],
    ['Home', 2, 0],
    ['End', 0, 2],
  ])('menuIndexAfter_When%sIsPressedOnItem%i_MovesToItem%i', (key, current, expected) => {
    expect(menuIndexAfter(key, current, 3)).toBe(expected)
  })

  it('menuIndexAfter_WhenNoItemHasTheFocus_ArrowDownGoesToTheFirst', () => {
    expect(menuIndexAfter('ArrowDown', -1, 3)).toBe(0)
  })

  it('menuIndexAfter_WhenNoItemHasTheFocus_ArrowUpGoesToTheLast', () => {
    expect(menuIndexAfter('ArrowUp', -1, 3)).toBe(2)
  })

  it('menuIndexAfter_WhenTheKeyDoesNotMove_ReturnsUndefined', () => {
    expect(menuIndexAfter('Enter', 1, 3)).toBeUndefined()
  })

  it('menuIndexAfter_WhenTheMenuIsEmpty_ReturnsUndefined', () => {
    expect(menuIndexAfter('ArrowDown', -1, 0)).toBeUndefined()
  })
})

describe('trapIndexAfter', () => {
  it('trapIndexAfter_WhenTabLeavesTheLastElement_GoesBackToTheFirst', () => {
    expect(trapIndexAfter(4, 5, false)).toBe(0)
  })

  it('trapIndexAfter_WhenShiftTabLeavesTheFirstElement_GoesToTheLast', () => {
    expect(trapIndexAfter(0, 5, true)).toBe(4)
  })

  it('trapIndexAfter_WhenTheFocusIsOutside_TabGoesToTheFirst', () => {
    expect(trapIndexAfter(-1, 5, false)).toBe(0)
  })

  it('trapIndexAfter_WhenTheFocusIsOutside_ShiftTabGoesToTheLast', () => {
    expect(trapIndexAfter(-1, 5, true)).toBe(4)
  })

  it('trapIndexAfter_WhenTheFocusMovesInside_LetsTheBrowserMoveIt', () => {
    expect(trapIndexAfter(1, 5, false)).toBeUndefined()
    expect(trapIndexAfter(3, 5, true)).toBeUndefined()
  })

  it('trapIndexAfter_WhenNothingCanTakeTheFocus_ReturnsUndefined', () => {
    expect(trapIndexAfter(-1, 0, false)).toBeUndefined()
  })
})
