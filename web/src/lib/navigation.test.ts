import { describe, expect, it } from 'vitest'
import { sectionOf } from './navigation'
import type { Route } from './router'

describe('sectionOf', () => {
  it.each<[Route, string]>([
    [{ name: 'home' }, 'files'],
    [{ name: 'files', path: 'Photos' }, 'files'],
    [{ name: 'files', path: '', share: '0d6e3a39-62f4-4c38-9d3c-3c2a3f4a1b2c' }, 'shared'],
    [{ name: 'shared' }, 'shared'],
    [{ name: 'trash' }, 'trash'],
    [{ name: 'links' }, 'links'],
    [{ name: 'chat', conversation: '0d6e3a39-62f4-4c38-9d3c-3c2a3f4a1b2c' }, 'chat'],
    [{ name: 'activity' }, 'activity'],
    [{ name: 'calendars' }, 'calendars'],
    [{ name: 'account' }, 'account'],
    [{ name: 'admin' }, 'admin'],
    [{ name: 'search', query: 'beach' }, 'search'],
    [{ name: 'not-found' }, 'none'],
  ])('sectionOf_WhenTheRouteIs%o_Returns%s', (route, section) => {
    expect(sectionOf(route)).toBe(section)
  })
})
