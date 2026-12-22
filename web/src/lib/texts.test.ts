import { describe, expect, it } from 'vitest'
import { canEditText, decodeText, encodeText, isMarkdown, isStrongTag, newTextFileName } from './texts'

const capabilities = { extensions: ['.txt', '.md', '.markdown'], maximumBytes: 100 }

describe('canEditText', () => {
  it.each([
    ['notes.txt', 10, true],
    ['README.MD', 100, true],
    ['notes.txt', 101, false],
    ['photo.jpg', 10, false],
    ['.txt', 10, false],
    ['notes', 10, false],
  ])('canEditText_WhenTheFileIs%sOf%iBytes_Returns%s', (name, size, expected) => {
    expect(canEditText(name, size, capabilities)).toBe(expected)
  })

  it('canEditText_WhenTheEntryIsAFolder_ReturnsFalse', () => {
    expect(canEditText('notes.txt', null, capabilities)).toBe(false)
  })
})

describe('isStrongTag', () => {
  it.each([
    ['"1a-2b"', true],
    ['W/"1a-2b"', false],
    ['', false],
    [null, false],
  ])('isStrongTag_WhenTheTagIs%s_Returns%s', (tag, expected) => {
    expect(isStrongTag(tag)).toBe(expected)
  })
})

describe('isMarkdown', () => {
  it.each([
    ['README.md', true],
    ['notes.Markdown', true],
    ['notes.txt', false],
  ])('isMarkdown_WhenTheNameIs%s_Returns%s', (name, expected) => {
    expect(isMarkdown(name)).toBe(expected)
  })
})

describe('decodeText', () => {
  it('decodeText_WhenTheBytesAreUtf8WithABomAndWindowsLines_KeepsBothForTheSave', () => {
    const bytes = new Uint8Array([0xef, 0xbb, 0xbf, 0x61, 0x0d, 0x0a, 0xc3, 0xa9])

    const decoded = decodeText(bytes.buffer)

    expect(decoded).toEqual({ text: 'a\r\né', byteOrderMark: true, lineBreak: '\r\n' })
  })

  it.each([
    ['not UTF-8', [0xff, 0xfe, 0x41]],
    ['binary with a zero byte', [0x61, 0x00, 0x62]],
  ])('decodeText_WhenTheBytesAre%s_ReturnsNull', (_, bytes) => {
    expect(decodeText(new Uint8Array(bytes).buffer)).toBeNull()
  })
})

describe('encodeText', () => {
  it('encodeText_WhenTheFileHadABomAndWindowsLines_WritesThemBack', () => {
    const encoded = encodeText('a\né', { byteOrderMark: true, lineBreak: '\r\n' })

    expect([...encoded]).toEqual([0xef, 0xbb, 0xbf, 0x61, 0x0d, 0x0a, 0xc3, 0xa9])
  })

  it('encodeText_WhenTheFileHadUnixLines_LeavesThem', () => {
    expect([...encodeText('a\r\nb', { byteOrderMark: false, lineBreak: '\n' })]).toEqual([0x61, 0x0a, 0x62])
  })
})

describe('newTextFileName', () => {
  it('newTextFileName_WhenTheNameHasNoExtension_AddsTheFirstExtensionTheEditorOpens', () => {
    expect(newTextFileName('  shopping list ', [], capabilities)).toEqual({ kind: 'ok', name: 'shopping list.txt' })
  })

  it('newTextFileName_WhenTheNameHasAnExtensionTheEditorOpens_KeepsIt', () => {
    expect(newTextFileName('Notes.MD', [], capabilities)).toEqual({ kind: 'ok', name: 'Notes.MD' })
  })

  it('newTextFileName_WhenTheExtensionIsNotText_RefusesIt', () => {
    expect(newTextFileName('photo.jpg', [], capabilities)).toEqual({ kind: 'not-text' })
  })

  it('newTextFileName_WhenTheNameIsBlank_RefusesIt', () => {
    expect(newTextFileName('   ', [], capabilities)).toEqual({ kind: 'empty' })
  })

  it('newTextFileName_WhenAnEntryHasTheName_RefusesIt', () => {
    expect(newTextFileName('todo', ['todo.txt'], capabilities)).toEqual({ kind: 'exists', name: 'todo.txt' })
  })

  it('newTextFileName_WhenTheEditorOpensNothing_RefusesEveryName', () => {
    expect(newTextFileName('todo', [], { extensions: [], maximumBytes: 100 })).toEqual({ kind: 'not-text' })
  })
})
