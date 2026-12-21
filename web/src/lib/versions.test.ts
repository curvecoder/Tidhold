import { describe, expect, it } from 'vitest'
import { versionContentUrl, versionUrl, versionsUrl } from './versions'

describe('versionsUrl', () => {
  it('names the file and leaves the share out for the home', () => {
    expect(versionsUrl('Docs/plan a.txt')).toBe('/api/files/versions?path=Docs%2Fplan%20a.txt')
  })

  it('adds the share when the file is in one', () => {
    expect(versionsUrl('list.txt', 'abc')).toBe('/api/files/versions?path=list.txt&share=abc')
  })
})

describe('versionContentUrl', () => {
  it('reaches a version through its file', () => {
    expect(versionContentUrl('v1', 'notes.txt', 's')).toBe('/api/files/versions/v1/content?path=notes.txt&share=s')
  })
})

describe('versionUrl', () => {
  it('builds the restore address', () => {
    expect(versionUrl('v1', 'notes.txt', undefined, 'restore')).toBe('/api/files/versions/v1/restore?path=notes.txt')
  })

  it('builds the address of the version itself for a delete', () => {
    expect(versionUrl('v1', 'notes.txt')).toBe('/api/files/versions/v1?path=notes.txt')
  })
})
