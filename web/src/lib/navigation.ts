import type { Route } from './router'

/** The item of the side bar a screen belongs to. A search and a missing page belong to none of them. */
export type Section = 'files' | 'shared' | 'links' | 'trash' | 'chat' | 'activity' | 'calendars' | 'account' | 'admin' | 'search' | 'none'

export function sectionOf(route: Route): Section {
  switch (route.name) {
    case 'home':
      return 'files'
    case 'files':
      return route.share === undefined ? 'files' : 'shared'
    case 'shared':
    case 'links':
    case 'trash':
    case 'chat':
    case 'activity':
    case 'calendars':
    case 'account':
    case 'admin':
    case 'search':
      return route.name
    default:
      return 'none'
  }
}
