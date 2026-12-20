import { describe, expect, it } from 'vitest'
import { expiryText } from './trash'

const now = new Date('2026-12-20T10:00:00Z')

describe('expiryText', () => {
  it.each([
    ['2027-01-19T10:00:00Z', 'Deleted for good in 30 days'],
    ['2026-12-21T09:00:00Z', 'Deleted for good in 1 day'],
    ['2026-12-20T18:00:00Z', 'Deleted for good within a day'],
    ['2026-12-19T10:00:00Z', 'Deleted for good at the next clean-up'],
  ])('expiryText_WhenItExpiresAt%s_Returns%s', (expiresAt, text) => {
    expect(expiryText(expiresAt, now)).toBe(text)
  })
})
