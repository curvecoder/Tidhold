/*
 * What the service worker may keep (ADR 0035). Only the application shell, which is the same for every visitor: a phone
 * shared by a family must not keep anyone's files, listings or answers once they sign out. Anything not listed here goes
 * to the network untouched, so a new kind of private route can never be cached by mistake.
 */

/** How the worker answers a request: the page from the network first, a shell file from the cache first, or not at all. */
export type Route = 'page' | 'shell' | 'network'

export interface RequestFacts {
  readonly url: string
  readonly method: string
  readonly mode: string
}

export interface ResponseFacts {
  readonly ok: boolean
  readonly type: string
  readonly redirected: boolean
  readonly headers: { get(name: string): string | null }
}

const cachePrefix = 'tidhold-shell-'

// The interface routes in the URL fragment (ADR 0007), so opening the app always asks for the root page.
const pagePaths = new Set(['/', '/index.html'])

// The build writes the files whose names carry a hash of their content in the first folder (vite.config.ts).
const shellFolders = ['/assets/', '/icons/']
const shellFiles = new Set(['/manifest.webmanifest', '/favicon.svg'])

export function routeOf(request: RequestFacts, origin: string): Route {
  const url = new URL(request.url)
  if (request.method !== 'GET' || url.origin !== origin) {
    return 'network'
  }

  if (pagePaths.has(url.pathname)) {
    return request.mode === 'navigate' ? 'page' : 'network'
  }

  return shellFiles.has(url.pathname) || shellFolders.some((folder) => url.pathname.startsWith(folder)) ? 'shell' : 'network'
}

/** Whether an answer may go into the cache: a full answer of this origin that the server allows any cache to keep. */
export function mayKeep(response: ResponseFacts): boolean {
  if (!response.ok || response.type !== 'basic' || response.redirected) {
    return false
  }

  const directives = (response.headers.get('Cache-Control') ?? '').toLowerCase().split(',').map((directive) => directive.trim())
  return !directives.some((directive) => directive === 'no-store' || directive.startsWith('private'))
}

export function cacheNameOf(version: string): string {
  return `${cachePrefix}${version}`
}

/** The shells of earlier releases, deleted once the new worker takes over. Other caches are not the worker's. */
export function staleCaches(names: readonly string[], current: string): string[] {
  return names.filter((name) => name.startsWith(cachePrefix) && name !== current)
}
