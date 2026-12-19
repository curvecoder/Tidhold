import { describe, expect, it } from 'vitest'
import { downloadsText, expiryAfterDays, publicLinkUrl } from './links'

describe('publicLinkUrl', () => {
  it('publicLinkUrl_WhenGivenTheOriginAndAToken_BuildsTheVisitorAddress', () => {
    expect(publicLinkUrl('https://files.example.org', 'abc-_123')).toBe('https://files.example.org/s/abc-_123')
  })

  it('publicLinkUrl_WhenTheTokenHasReservedCharacters_EncodesThem', () => {
    expect(publicLinkUrl('https://files.example.org', 'a/b?c')).toBe('https://files.example.org/s/a%2Fb%3Fc')
  })
})

describe('expiryAfterDays', () => {
  it('expiryAfterDays_WhenGivenDays_AddsThemToNow', () => {
    expect(expiryAfterDays(new Date('2026-12-19T10:00:00Z'), 7)).toBe('2026-12-26T10:00:00.000Z')
  })
})

describe('downloadsText', () => {
  it('downloadsText_WhenTheLinkHasNoLimit_ShowsTheCountOnly', () => {
    expect(downloadsText(3, null)).toBe('3')
  })

  it('downloadsText_WhenTheLinkHasALimit_ShowsTheCountOfTheLimit', () => {
    expect(downloadsText(3, 10)).toBe('3 of 10')
  })
})
