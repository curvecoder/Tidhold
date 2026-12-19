/** Screens of the interface. The route lives in the URL fragment, which the browser never sends to the server. */
export type Route =
  | { name: 'home' | 'sign-in' | 'setup' | 'account' | 'admin' | 'not-found' }
  | { name: 'link'; token: string }

const simpleRoutes = new Map<string, Route>([
  ['', { name: 'home' }],
  ['sign-in', { name: 'sign-in' }],
  ['setup', { name: 'setup' }],
  ['account', { name: 'account' }],
  ['admin', { name: 'admin' }],
])

// Same alphabet and length bound as the server's link tokens (base64url, at most 64 characters).
const linkToken = /^link\/([A-Za-z0-9_-]{1,64})$/

export function parseRoute(hash: string): Route {
  const path = hash.replace(/^#\/?/, '')
  const token = linkToken.exec(path)?.[1]
  if (token !== undefined) {
    return { name: 'link', token }
  }

  return simpleRoutes.get(path) ?? { name: 'not-found' }
}

export function hrefOf(route: Route): string {
  if (route.name === 'link') {
    return `#/link/${route.token}`
  }

  return route.name === 'home' ? '#/' : `#/${route.name}`
}

/**
 * Address an administrator sends to a user. The token sits in the fragment so that it never reaches a server log, a proxy
 * log or a Referer header.
 */
export function accountLinkUrl(origin: string, token: string): string {
  return `${origin}/${hrefOf({ name: 'link', token })}`
}
