import { describe, expect, it } from 'vitest'
import { circlePath, iconShapes, roundedRectPath } from './icons'

describe('circlePath', () => {
  it('circlePath_WhenGivenACentreAndRadius_DrawsTwoHalfArcsFromTheLeftEdge', () => {
    expect(circlePath(12, 10, 3)).toBe('M9 10a3 3 0 1 0 6 0a3 3 0 1 0 -6 0z')
  })
})

describe('roundedRectPath', () => {
  it('roundedRectPath_WhenTheRadiusIsZero_DrawsASquareCornerRectangle', () => {
    expect(roundedRectPath(2, 3, 10, 6, 0)).toBe('M2 3h10v6h-10z')
  })

  it('roundedRectPath_WhenTheRadiusIsGiven_RoundsEachCorner', () => {
    expect(roundedRectPath(0, 0, 10, 8, 2)).toBe('M2 0h6a2 2 0 0 1 2 2v4a2 2 0 0 1 -2 2h-6a2 2 0 0 1 -2 -2v-4a2 2 0 0 1 2 -2z')
  })

  it('roundedRectPath_WhenTheRadiusIsLargerThanHalfTheSide_KeepsItToHalf', () => {
    expect(roundedRectPath(0, 0, 4, 4, 9)).toBe(roundedRectPath(0, 0, 4, 4, 2))
  })
})

describe('iconShapes', () => {
  it('iconShapes_ForEveryIcon_DrawsAtLeastOneShape', () => {
    for (const [name, shapes] of Object.entries(iconShapes)) {
      expect(shapes.length, name).toBeGreaterThan(0)
    }
  })
})
