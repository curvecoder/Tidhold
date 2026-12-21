import { describe, expect, it } from 'vitest'
import type { SearchResult } from './contracts'
import { folderRouteOf, placeOf } from './search'

const result = (overrides: Partial<SearchResult>): SearchResult => ({
  share: null,
  shareName: null,
  ownerName: null,
  path: 'Docs/report.pdf',
  name: 'report.pdf',
  isFolder: false,
  size: 10,
  modifiedAt: '2026-12-21T09:00:00Z',
  ...overrides,
})

describe('folderRouteOf', () => {
  it('opens the folder that holds a file of the home', () => {
    expect(folderRouteOf(result({}))).toEqual({ name: 'files', path: 'Docs' })
  })

  it('opens a folder itself', () => {
    expect(folderRouteOf(result({ path: 'Docs/2026', name: '2026', isFolder: true }))).toEqual({ name: 'files', path: 'Docs/2026' })
  })

  it('opens the folder in its share', () => {
    const share = '0b0f1d2e-3c4d-4e5f-8a6b-7c8d9e0f1a2b'
    expect(folderRouteOf(result({ share, path: 'plage.jpg', name: 'plage.jpg' }))).toEqual({ name: 'files', path: '', share })
  })
})

describe('placeOf', () => {
  it('names the home for a file at its top', () => {
    expect(placeOf(result({ path: 'a.txt', name: 'a.txt' }), 'Your files')).toBe('Your files')
  })

  it('names the folder below the home', () => {
    expect(placeOf(result({}), 'Your files')).toBe('Your files / Docs')
  })

  it('names the shared folder and its owner', () => {
    expect(placeOf(result({ share: 'x', shareName: 'Photos', ownerName: 'Ana', path: '2026/plage.jpg' }), 'Your files')).toBe('Photos (Ana) / 2026')
  })
})
