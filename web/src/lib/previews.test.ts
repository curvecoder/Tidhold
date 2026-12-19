import { describe, expect, it } from 'vitest'
import { hasExtension, previewUrl, thumbnailUrl } from './previews'

describe('previews', () => {
  it.each([
    ['photo.JPG', true],
    ['archive.tar.gz', false],
    ['README', false],
    ['.png', false],
  ])('hasExtension_WhenTheNameIs%s_Returns%s', (name, expected) => {
    expect(hasExtension(name, ['.jpg', '.png'])).toBe(expected)
  })

  it('thumbnailUrl_WhenTheFileIsInAShare_NamesTheShare', () => {
    expect(thumbnailUrl('Trips/a b.jpg', 'f00')).toBe('/api/files/thumbnail?path=Trips%2Fa%20b.jpg&share=f00')
  })

  it('previewUrl_WhenTheFileIsInTheHome_NamesOnlyThePath', () => {
    expect(previewUrl('report.pdf')).toBe('/api/files/preview?path=report.pdf')
  })
})
