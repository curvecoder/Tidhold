import { describe, expect, it } from 'vitest'
import { cacheNameOf, mayKeep, routeOf, staleCaches } from './policy'

const origin = 'https://cloud.example'

function get(path: string, mode = 'cors', method = 'GET') {
  return { url: `${origin}${path}`, method, mode }
}

function response(cacheControl: string | null, overrides: Partial<{ ok: boolean; type: string; redirected: boolean }> = {}) {
  return {
    ok: true,
    type: 'basic',
    redirected: false,
    headers: new Headers(cacheControl === null ? {} : { 'Cache-Control': cacheControl }),
    ...overrides,
  }
}

describe('routeOf', () => {
  it('routeOf_WhenTheAppIsOpened_ServesThePageFromTheNetworkFirst', () => {
    expect(routeOf(get('/', 'navigate'), origin)).toBe('page')
    expect(routeOf(get('/index.html?from=home', 'navigate'), origin)).toBe('page')
  })

  it('routeOf_WhenAShellFileIsAsked_ServesItFromTheCache', () => {
    expect(routeOf(get('/assets/index-CrhiviNZ.js'), origin)).toBe('shell')
    expect(routeOf(get('/manifest.webmanifest'), origin)).toBe('shell')
    expect(routeOf(get('/icons/icon-192.png'), origin)).toBe('shell')
    expect(routeOf(get('/favicon.svg'), origin)).toBe('shell')
  })

  it.each([
    '/api/state',
    '/api/files/content?path=a.jpg',
    '/api/files/media?path=a.mp4',
    '/api/files/thumbnail?path=a.jpg',
    '/dav/Photos/a.jpg',
    '/dav-shares/family/a.jpg',
    '/s/abc123',
    '/s/abc123/media?path=a.jpg',
    '/health/live',
    '/sw.js',
    '/robots.txt',
  ])('routeOf_WhenPrivateOrUnknownPathIs%s_LeavesItToTheNetwork', (path) => {
    expect(routeOf(get(path), origin)).toBe('network')
    expect(routeOf(get(path, 'navigate'), origin)).toBe('network')
  })

  it('routeOf_WhenTheRequestIsNotARead_LeavesItToTheNetwork', () => {
    expect(routeOf(get('/assets/index-CrhiviNZ.js', 'cors', 'POST'), origin)).toBe('network')
  })

  it('routeOf_WhenAnotherOriginIsAsked_LeavesItToTheNetwork', () => {
    expect(routeOf({ url: 'https://other.example/assets/a.js', method: 'GET', mode: 'cors' }, origin)).toBe('network')
  })

  it('routeOf_WhenThePageIsFetchedWithoutNavigation_LeavesItToTheNetwork', () => {
    expect(routeOf(get('/'), origin)).toBe('network')
  })
})

describe('mayKeep', () => {
  it('mayKeep_WhenTheAnswerIsAPublicFile_KeepsIt', () => {
    expect(mayKeep(response('no-cache'))).toBe(true)
    expect(mayKeep(response('public, max-age=31536000, immutable'))).toBe(true)
    expect(mayKeep(response(null))).toBe(true)
  })

  it.each(['no-store', 'private', 'private, max-age=60', 'No-Store'])('mayKeep_WhenCacheControlIs%s_RefusesIt', (cacheControl) => {
    expect(mayKeep(response(cacheControl))).toBe(false)
  })

  it('mayKeep_WhenTheAnswerFailedOrCameFromElsewhere_RefusesIt', () => {
    expect(mayKeep(response(null, { ok: false }))).toBe(false)
    expect(mayKeep(response(null, { type: 'opaque' }))).toBe(false)
    expect(mayKeep(response(null, { redirected: true }))).toBe(false)
  })
})

describe('caches of the shell', () => {
  it('cacheNameOf_WhenAVersionIsGiven_NamesTheCacheOfThatRelease', () => {
    expect(cacheNameOf('3f2a9c')).toBe('tidhold-shell-3f2a9c')
  })

  it('staleCaches_WhenANewReleaseIsActive_ListsTheOlderShellsOnly', () => {
    const names = ['tidhold-shell-old1', 'tidhold-shell-new', 'tidhold-shell-old2', 'other-cache']

    expect(staleCaches(names, 'tidhold-shell-new')).toEqual(['tidhold-shell-old1', 'tidhold-shell-old2'])
  })
})
