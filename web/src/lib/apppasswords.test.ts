import { describe, expect, it } from 'vitest'
import { davAddress, davSharesAddress, newestFirst } from './apppasswords'

describe('davAddress', () => {
  it.each([
    ['https://cloud.example.org', 'https://cloud.example.org/dav/'],
    ['http://192.168.1.5:5000', 'http://192.168.1.5:5000/dav/'],
  ])('davAddress_WhenTheSiteIs%s_Returns%s', (origin, address) => {
    expect(davAddress(origin)).toBe(address)
  })
})

describe('davSharesAddress', () => {
  it('davSharesAddress_WhenTheSiteIsGiven_ReturnsTheFolderOfShares', () => {
    expect(davSharesAddress('https://cloud.example.org')).toBe('https://cloud.example.org/dav-shares/')
  })
})

describe('newestFirst', () => {
  it('newestFirst_WhenPasswordsAreListed_PutsTheLatestCreatedFirst', () => {
    const older = { id: '1', name: 'Phone', createdAt: '2026-12-01T10:00:00Z', lastUsedAt: null, folder: null, folderDetached: false, scope: 'files' as const }
    const newer = { id: '2', name: 'Laptop', createdAt: '2026-12-20T10:00:00Z', lastUsedAt: null, folder: null, folderDetached: false, scope: 'files' as const }

    expect(newestFirst([older, newer]).map((password) => password.name)).toEqual(['Laptop', 'Phone'])
  })
})
