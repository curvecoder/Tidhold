/** Screens of the interface. The route lives in the URL fragment, which the browser never sends to the server. */
export type Route =
  | { name: 'home' | 'sign-in' | 'setup' | 'account' | 'admin' | 'shared' | 'links' | 'trash' | 'activity' | 'calendars' | 'not-found' }
  | { name: 'link'; token: string }
  | { name: 'files'; path: string; share?: string }
  | { name: 'chat'; conversation?: string }
  | { name: 'search'; query: string }

const simpleRoutes = new Map<string, Route>([
  ['', { name: 'home' }],
  ['sign-in', { name: 'sign-in' }],
  ['setup', { name: 'setup' }],
  ['account', { name: 'account' }],
  ['admin', { name: 'admin' }],
  ['shared', { name: 'shared' }],
  ['links', { name: 'links' }],
  ['trash', { name: 'trash' }],
  ['chat', { name: 'chat' }],
  ['activity', { name: 'activity' }],
  ['calendars', { name: 'calendars' }],
])

// Same alphabet and length bound as the server's link tokens (base64url, at most 64 characters).
const linkToken = /^link\/([A-Za-z0-9_-]{1,64})$/

const folder = /^files(?:\/(.*))?$/
// A share id is a GUID. Anything else after shared/ names no share.
const shareFolder = /^shared\/([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})(?:\/(.*))?$/
const searchText = /^search\/(.+)$/
const conversation = /^chat\/([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})$/

export function parseRoute(hash: string): Route {
  const path = hash.replace(/^#\/?/, '')
  const token = linkToken.exec(path)?.[1]
  if (token !== undefined) {
    return { name: 'link', token }
  }

  const conversationId = conversation.exec(path)?.[1]
  if (conversationId !== undefined) {
    return { name: 'chat', conversation: conversationId }
  }

  const searched = searchText.exec(path)?.[1]
  if (searched !== undefined) {
    const route = parseFolder(searched)
    return route.name === 'files' ? { name: 'search', query: route.path } : route
  }

  const folderPath = folder.exec(path)
  if (folderPath !== null) {
    return parseFolder(folderPath[1] ?? '')
  }

  const sharePath = shareFolder.exec(path)
  if (sharePath !== null) {
    const route = parseFolder(sharePath[2] ?? '')
    return route.name === 'files' ? { ...route, share: sharePath[1] } : route
  }

  return simpleRoutes.get(path) ?? { name: 'not-found' }
}

function parseFolder(encoded: string): Route {
  try {
    return { name: 'files', path: encoded.split('/').map(decodeURIComponent).join('/') }
  } catch (error) {
    // decodeURIComponent throws URIError on a malformed escape: such an address names no folder.
    if (error instanceof URIError) {
      return { name: 'not-found' }
    }

    throw error
  }
}

export function hrefOf(route: Route): string {
  if (route.name === 'link') {
    return `#/link/${route.token}`
  }

  if (route.name === 'files') {
    const encoded = route.path.split('/').map(encodeURIComponent).join('/')
    if (route.share !== undefined) {
      return route.path === '' ? `#/shared/${route.share}` : `#/shared/${route.share}/${encoded}`
    }

    return route.path === '' ? '#/' : `#/files/${encoded}`
  }

  if (route.name === 'search') {
    return `#/search/${encodeURIComponent(route.query)}`
  }

  if (route.name === 'chat' && route.conversation !== undefined) {
    return `#/chat/${route.conversation}`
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
