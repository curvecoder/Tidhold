/*
 * The service worker of the installable app (ADR 0035), built to /sw.js. It keeps the application shell so the app opens
 * at once and, with the server out of reach, still opens and says so. Everything else, files, listings, media, WebDAV
 * and public links, goes to the network untouched (policy.ts).
 */
import { cacheNameOf, mayKeep, routeOf, staleCaches } from './policy'

interface ExtendableEvent extends Event {
  waitUntil(work: Promise<unknown>): void
}

interface FetchEvent extends ExtendableEvent {
  readonly request: Request
  respondWith(response: Promise<Response>): void
}

interface WorkerScope {
  readonly location: Location
  readonly clients: { claim(): Promise<void> }
  skipWaiting(): Promise<void>
  addEventListener(type: 'install' | 'activate', listener: (event: ExtendableEvent) => void): void
  addEventListener(type: 'fetch', listener: (event: FetchEvent) => void): void
}

// The DOM types of the project describe a window. A worker's global scope is this one.
const scope = globalThis as unknown as WorkerScope

// Both replaced by the build (vite.config.ts): a hash of the release's files, and their addresses separated by spaces.
const cacheName = cacheNameOf('__TIDHOLD_SHELL_VERSION__')
const shellFiles = '__TIDHOLD_SHELL_FILES__'.split(' ')
const pageKey = '/'

scope.addEventListener('install', (event) => {
  // A new release takes over at once: its page names files the old worker never kept.
  event.waitUntil(
    caches
      .open(cacheName)
      .then((cache) => cache.addAll(shellFiles))
      .then(() => scope.skipWaiting()),
  )
})

scope.addEventListener('activate', (event) => {
  event.waitUntil(
    caches
      .keys()
      .then((names) => Promise.all(staleCaches(names, cacheName).map((name) => caches.delete(name))))
      .then(() => scope.clients.claim()),
  )
})

scope.addEventListener('fetch', (event) => {
  const route = routeOf(event.request, scope.location.origin)
  if (route === 'network') {
    return
  }

  event.respondWith(route === 'page' ? pageFromNetworkFirst(event.request) : shellFromCacheFirst(event.request))
})

// The page is asked from the server each time, so a new release is seen at once. The kept copy only opens the app offline.
async function pageFromNetworkFirst(request: Request): Promise<Response> {
  const cache = await caches.open(cacheName)
  try {
    const response = await fetch(request)
    if (mayKeep(response)) {
      await cache.put(pageKey, response.clone())
    }

    return response
  } catch (error) {
    // fetch fails only when no answer came back. The kept page opens and tells the person the server cannot be reached.
    const kept = await cache.match(pageKey)
    if (kept === undefined) {
      throw error
    }

    return kept
  }
}

// Shell files never change under their name within a release, and each release has its own cache.
async function shellFromCacheFirst(request: Request): Promise<Response> {
  const cache = await caches.open(cacheName)
  const kept = await cache.match(request)
  if (kept !== undefined) {
    return kept
  }

  const response = await fetch(request)
  if (mayKeep(response)) {
    await cache.put(request, response.clone())
  }

  return response
}
