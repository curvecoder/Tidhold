import { describe, expect, it } from 'vitest'
import { accountLinkUrl, hrefOf, parseRoute } from './router'

describe('parseRoute', () => {
  it.each([
    ['', 'home'],
    ['#/', 'home'],
    ['#/sign-in', 'sign-in'],
    ['#/setup', 'setup'],
    ['#/account', 'account'],
    ['#/admin', 'admin'],
    ['#/trash', 'trash'],
    ['#/links', 'links'],
    ['#/chat', 'chat'],
    ['#/activity', 'activity'],
    ['#/calendars', 'calendars'],
    ['#/elsewhere', 'not-found'],
  ])('parseRoute_WhenTheHashIs%s_Returns%s', (hash, name) => {
    expect(parseRoute(hash).name).toBe(name)
  })

  it('parseRoute_WhenTheHashHoldsALinkToken_ReturnsTheToken', () => {
    expect(parseRoute('#/link/AbC_d-9')).toEqual({ name: 'link', token: 'AbC_d-9' })
  })

  it.each(['#/link/', '#/link/has space', '#/link/a/b', `#/link/${'a'.repeat(65)}`])(
    'parseRoute_WhenTheLinkTokenIsMalformed_ReturnsNotFound(%s)',
    (hash) => {
      expect(parseRoute(hash).name).toBe('not-found')
    },
  )
})

describe('search routes', () => {
  it('parseRoute_WhenTheHashNamesASearch_ReturnsItsText', () => {
    expect(parseRoute('#/search/rapport%20annuel')).toEqual({ name: 'search', query: 'rapport annuel' })
  })

  it('hrefOf_WhenTheRouteIsASearch_EscapesItsText', () => {
    expect(hrefOf({ name: 'search', query: 'a/b c' })).toBe('#/search/a%2Fb%20c')
  })

  it('parseRoute_WhenTheSearchTextIsMalformed_ReturnsNotFound', () => {
    expect(parseRoute('#/search/%E0%A4%A').name).toBe('not-found')
  })
})

describe('chat routes', () => {
  it('parseRoute_WhenTheHashNamesAConversation_ReturnsItsId', () => {
    expect(parseRoute('#/chat/0f8fad5b-d9cb-469f-a165-70867728950e')).toEqual({ name: 'chat', conversation: '0f8fad5b-d9cb-469f-a165-70867728950e' })
  })

  it('parseRoute_WhenTheConversationIdIsNotAGuid_ReturnsNotFound', () => {
    expect(parseRoute('#/chat/abc').name).toBe('not-found')
  })

  it('hrefOf_WhenTheRouteIsAConversation_ReturnsItsAddress', () => {
    expect(hrefOf({ name: 'chat', conversation: '0f8fad5b-d9cb-469f-a165-70867728950e' })).toBe('#/chat/0f8fad5b-d9cb-469f-a165-70867728950e')
    expect(hrefOf({ name: 'chat' })).toBe('#/chat')
  })
})

describe('hrefOf', () => {
  it('hrefOf_WhenTheRouteIsALink_PutsTheTokenInTheHash', () => {
    expect(hrefOf({ name: 'link', token: 'abc' })).toBe('#/link/abc')
  })

  it('hrefOf_WhenTheRouteIsHome_ReturnsTheRootHash', () => {
    expect(hrefOf({ name: 'home' })).toBe('#/')
  })

  it('accountLinkUrl_WhenGivenAnOrigin_KeepsTheTokenOutOfThePath', () => {
    expect(accountLinkUrl('https://cloud.example', 'abc')).toBe('https://cloud.example/#/link/abc')
  })

  it.each(['sign-in', 'setup', 'account', 'admin', 'calendars'] as const)('hrefOf_WhenTheRouteIs%s_RoundTrips', (name) => {
    expect(parseRoute(hrefOf({ name })).name).toBe(name)
  })
})

describe('files routes', () => {
  it('parseRoute_WhenTheHashNamesAFolder_DecodesEachSegment', () => {
    expect(parseRoute('#/files/Photos/Summer%202026')).toEqual({ name: 'files', path: 'Photos/Summer 2026' })
  })

  it('parseRoute_WhenTheHashNamesNoFolder_ReturnsTheHome', () => {
    expect(parseRoute('#/files')).toEqual({ name: 'files', path: '' })
  })

  it('parseRoute_WhenASegmentIsBadlyEncoded_ReturnsNotFound', () => {
    expect(parseRoute('#/files/%E0%A4%A').name).toBe('not-found')
  })

  it('hrefOf_WhenTheRouteIsAFolder_EncodesEachSegment', () => {
    expect(hrefOf({ name: 'files', path: 'Photos/Summer 2026/a#b' })).toBe('#/files/Photos/Summer%202026/a%23b')
  })

  it('hrefOf_WhenTheFolderIsTheHome_ReturnsTheRootHash', () => {
    expect(hrefOf({ name: 'files', path: '' })).toBe('#/')
  })
})

describe('share routes', () => {
  const id = '0b5c8f0e-1a2b-4c3d-8e9f-0a1b2c3d4e5f'

  it('parseRoute_WhenTheHashNamesTheSharedList_ReturnsIt', () => {
    expect(parseRoute('#/shared')).toEqual({ name: 'shared' })
  })

  it('parseRoute_WhenTheHashNamesAShareFolder_ReturnsTheShareAndThePath', () => {
    expect(parseRoute(`#/shared/${id}/Photos/Summer%202026`)).toEqual({ name: 'files', share: id, path: 'Photos/Summer 2026' })
  })

  it('parseRoute_WhenTheHashNamesTheShareItself_ReturnsAnEmptyPath', () => {
    expect(parseRoute(`#/shared/${id}`)).toEqual({ name: 'files', share: id, path: '' })
  })

  it('parseRoute_WhenTheShareIdIsNotAnId_ReturnsNotFound', () => {
    expect(parseRoute('#/shared/not-an-id').name).toBe('not-found')
  })

  it('hrefOf_WhenTheFolderIsInAShare_KeepsTheShareInTheHash', () => {
    expect(hrefOf({ name: 'files', share: id, path: 'a b' })).toBe(`#/shared/${id}/a%20b`)
    expect(hrefOf({ name: 'files', share: id, path: '' })).toBe(`#/shared/${id}`)
  })

  it('hrefOf_WhenTheRouteIsTheSharedList_ReturnsItsHash', () => {
    expect(hrefOf({ name: 'shared' })).toBe('#/shared')
  })
})
