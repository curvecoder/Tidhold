import { describe, expect, it } from 'vitest'
import { kindOf } from './kinds'

describe('kindOf', () => {
  it.each([
    ['beach.JPG', 'image'],
    ['film.mkv', 'video'],
    ['song.flac', 'audio'],
    ['invoice.pdf', 'pdf'],
    ['letter.docx', 'document'],
    ['budget.ods', 'sheet'],
    ['talk.pptx', 'slides'],
    ['photos.tar.gz', 'archive'],
    ['script.ps1', 'code'],
    ['notes.md', 'text'],
  ])('kindOf_WhenTheFileIs%s_Returns%s', (name, kind) => {
    expect(kindOf(name, false)).toBe(kind)
  })

  it('kindOf_WhenTheEntryIsAFolder_ReturnsFolderWhateverItsName', () => {
    expect(kindOf('pictures.jpg', true)).toBe('folder')
  })

  it.each(['README', 'archive.unknownext', '.hidden'])('kindOf_WhenTheTypeIsUnknown_ReturnsOther (%s)', (name) => {
    expect(kindOf(name, false)).toBe('other')
  })
})
