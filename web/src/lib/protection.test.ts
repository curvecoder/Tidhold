import { describe, expect, it } from 'vitest'
import type { ProtectedFolder } from './contracts'
import { holdsLocked, isUnlocked, protectionOf, untilNextLock } from './protection'

const now = Date.parse('2026-12-29T10:00:00Z')
const folder = (path: string, unlockedUntil: string | null = null): ProtectedFolder => ({ id: path, path, createdAt: '2026-12-01T10:00:00Z', unlockedUntil })

describe('protectionOf', () => {
  const folders = [folder('Photos'), folder('Papers/Scans')]

  it.each([
    ['Photos', 'Photos'],
    ['Photos/2026/a.jpg', 'Photos'],
    ['Papers/Scans', 'Papers/Scans'],
  ])('finds the folder that holds %s', (path, expected) => {
    expect(protectionOf(folders, path)?.path).toBe(expected)
  })

  it.each(['', 'Photos to sort', 'Papers', 'photos'])('finds nothing for "%s"', (path) => {
    expect(protectionOf(folders, path)).toBeUndefined()
  })
})

describe('isUnlocked', () => {
  it('follows the server, whatever the clock of the device says', () => {
    expect(isUnlocked(folder('a'))).toBe(false)
    expect(isUnlocked(folder('a', '2020-01-01T00:00:00Z'))).toBe(true)
  })
})

describe('holdsLocked', () => {
  it('finds a locked folder below, not an unlocked one nor a name that starts the same', () => {
    const folders = [folder('Family/Scans'), folder('Work/Old', '2026-12-29T10:10:00Z')]

    expect(holdsLocked(folders, 'Family')).toBe(true)
    expect(holdsLocked(folders, 'Family/Scans')).toBe(false)
    expect(holdsLocked(folders, 'Fam')).toBe(false)
    expect(holdsLocked(folders, 'Work')).toBe(false)
  })
})

describe('untilNextLock', () => {
  it('waits for the first folder that locks itself', () => {
    expect(untilNextLock([folder('a', '2026-12-29T10:05:00Z'), folder('b', '2026-12-29T10:01:00Z'), folder('c')], now, 1800)).toBe(60_000)
    expect(untilNextLock([folder('a')], now, 1800)).toBeNull()
  })

  it('asks again now and then when the clocks differ', () => {
    expect(untilNextLock([folder('a', '2026-12-29T09:00:00Z')], now, 1800)).toBe(10_000)
    expect(untilNextLock([folder('a', '2026-12-29T14:00:00Z')], now, 1800)).toBe(1_800_000)
  })
})
