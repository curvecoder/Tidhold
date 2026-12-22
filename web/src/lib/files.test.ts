import { describe, expect, it } from 'vitest'
import { archiveUrl, breadcrumbs, canManage, canWrite, contentUrl, formatSize, joinPath, listUrl, parentOf, spaceQuery } from './files'

describe('paths', () => {
  it('joinPath_WhenTheFolderIsTheHome_ReturnsTheName', () => {
    expect(joinPath('', 'a.txt')).toBe('a.txt')
  })

  it('joinPath_WhenTheFolderHasAPath_SeparatesWithASlash', () => {
    expect(joinPath('Photos/2026', 'a.jpg')).toBe('Photos/2026/a.jpg')
  })

  it.each([
    ['Photos/2026/a.jpg', 'Photos/2026'],
    ['a.jpg', ''],
    ['', ''],
  ])('parentOf_WhenThePathIs%s_Returns%s', (path, parent) => {
    expect(parentOf(path)).toBe(parent)
  })

  it('breadcrumbs_WhenThePathHasFolders_ListsEachWithItsPath', () => {
    expect(breadcrumbs('Photos/2026')).toEqual([
      { name: 'Photos', path: 'Photos' },
      { name: '2026', path: 'Photos/2026' },
    ])
  })

  it('breadcrumbs_WhenThePathIsTheHome_ReturnsNothing', () => {
    expect(breadcrumbs('')).toEqual([])
  })

  it('contentUrl_WhenThePathHoldsReservedCharacters_EncodesThem', () => {
    expect(contentUrl('a b/c&d=e#f')).toBe('/api/files/content?path=a%20b%2Fc%26d%3De%23f')
  })

  it('archiveUrl_WhenAFolderOfAShareIsGiven_NamesThePathAndTheShare', () => {
    expect(archiveUrl('a b/c', 'f00d')).toBe('/api/files/archive?path=a%20b%2Fc&share=f00d')
  })

  it('listUrl_WhenThePathIsTheHome_SendsAnEmptyPath', () => {
    expect(listUrl('')).toBe('/api/files/list?path=')
  })
})

describe('formatSize', () => {
  it.each([
    [0, '0 B'],
    [1023, '1,023 B'],
    [1536, '1.5 KB'],
    [5 * 1024 * 1024, '5 MB'],
    [3.25 * 1024 * 1024 * 1024, '3.3 GB'],
  ])('formatSize_WhenGiven%s_Returns%s', (bytes, text) => {
    expect(formatSize(bytes, 'en-US')).toBe(text)
  })
})

describe('formatSize in French', () => {
  it('formatSize_WhenTheLanguageIsFrench_WritesUnitsInOctets', () => {
    expect(formatSize(1536, 'fr').replace(/\s/g, ' ')).toBe('1,5 Ko')
    expect(formatSize(6, 'fr').replace(/\s/g, ' ')).toBe('6 o')
    expect(formatSize(5 * 1024 * 1024 * 1024, 'fr-FR').replace(/\s/g, ' ')).toBe('5 Go')
  })
})

describe('urls in a share', () => {
  it('contentUrl_WhenAShareIsGiven_AddsItToTheQuery', () => {
    expect(contentUrl('a b', 'abc')).toBe('/api/files/content?path=a%20b&share=abc')
  })

  it('listUrl_WhenAShareIsGiven_AddsItToTheQuery', () => {
    expect(listUrl('', 'abc')).toBe('/api/files/list?path=&share=abc')
  })

  it('spaceQuery_WhenAShareIsGivenOrNot_BuildsTheQuery', () => {
    expect(spaceQuery(undefined, '?')).toBe('')
    expect(spaceQuery('abc', '?')).toBe('?share=abc')
  })
})

describe('rights', () => {
  it.each([
    ['owner', true, true],
    ['manage', true, true],
    ['write', true, false],
    ['read', false, false],
  ] as const)('canWriteAndCanManage_WhenAccessIs%s_Returns%s%s', (access, write, manage) => {
    expect(canWrite(access)).toBe(write)
    expect(canManage(access)).toBe(manage)
  })
})
