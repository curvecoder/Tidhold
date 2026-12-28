/*
 * The service worker of the installable app (ADR 0035), built to /sw.js. It keeps the application shell so the app opens
 * at once and, with the server out of reach, still opens and says so. Everything else, files, listings, media, WebDAV
 * and public links, goes to the network untouched (policy.ts). It also shows the Web Push notifications of ADR 0055.
 */
import { noticeOf, targetOf } from './notifications'
import { cacheNameOf, mayKeep, routeOf, staleCaches } from './policy'

interface ExtendableEvent extends Event {
  waitUntil(work: Promise<unknown>): void
}

interface FetchEvent extends ExtendableEvent {
  readonly request: Request
  respondWith(response: Promise<Response>): void
}

interface PushEvent extends ExtendableEvent {
  readonly data: { text(): string } | null
}

interface NotificationEvent extends ExtendableEvent {
  readonly notification: Notification & { readonly data: unknown }
}

interface WindowClient {
  readonly url: string
  focus(): Promise<WindowClient>
  navigate(url: string): Promise<WindowClient | null>
}

interface WorkerScope {
  readonly location: Location
  readonly clients: {
    claim(): Promise<void>
    matchAll(options: { type: 'window'; includeUncontrolled: boolean }): Promise<WindowClient[]>
    openWindow(url: string): Promise<WindowClient | null>
  }
  readonly registration: {
    showNotification(title: string, options: NotificationOptions): Promise<void>
  }
  skipWaiting(): Promise<void>
  addEventListener(type: 'install' | 'activate', listener: (event: ExtendableEvent) => void): void
  addEventListener(type: 'fetch', listener: (event: FetchEvent) => void): void
  addEventListener(type: 'push', listener: (event: PushEvent) => void): void
  addEventListener(type: 'notificationclick', listener: (event: NotificationEvent) => void): void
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

// In the background, and without failing the page: a full disk only means it will not open offline.
function keep(cache: Cache, key: RequestInfo, response: Response) {
  cache.put(key, response).catch((error: unknown) => console.warn('The page could not be kept for offline use.', error))
}

// The page is asked from the server each time, so a new release is seen at once. The kept copy only opens the app offline.
async function pageFromNetworkFirst(request: Request): Promise<Response> {
  const cache = await caches.open(cacheName)
  try {
    const response = await fetch(request)
    if (mayKeep(response)) {
      keep(cache, pageKey, response.clone())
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
    keep(cache, request, response.clone())
  }

  return response
}

scope.addEventListener('push', (event) => {
  // Browsers require each push to show a notification, so even an empty or unreadable one shows a plain notice.
  const notice = noticeOf(event.data?.text() ?? '')
  event.waitUntil(
    scope.registration.showNotification(notice.title, {
      body: notice.body,
      tag: notice.tag,
      icon: '/icons/icon-192.png',
      data: notice.url,
    }),
  )
})

scope.addEventListener('notificationclick', (event) => {
  event.notification.close()
  const data = event.notification.data
  const target = targetOf(typeof data === 'string' ? data : '/', scope.location.origin)
  event.waitUntil(openApp(target))
})

// A tab of the app already open is brought forward and taken to the address, rather than opening a second one.
async function openApp(target: string): Promise<void> {
  const windows = await scope.clients.matchAll({ type: 'window', includeUncontrolled: true })
  const open = windows.find((client) => new URL(client.url).origin === scope.location.origin)
  if (open === undefined) {
    await scope.clients.openWindow(target)
    return
  }

  await open.focus()
  await open.navigate(target)
}
