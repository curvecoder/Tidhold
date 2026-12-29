import type { ApiClient } from './api'
import { isAppleMobile } from './install.svelte'
import { t } from './i18n.svelte'

/**
 * Notifications on this device by Web Push (ADR 0055): what the browser can do, and the subscription the server keeps for
 * it. The browser's push service gives an address and two keys. The server encrypts each notification for them.
 */

export type PushAvailability = 'ready' | 'unsupported' | 'needs-install' | 'denied'

/** What the page knows about the browser it runs in, read by {@link currentEnvironment}. */
export interface PushEnvironment {
  serviceWorker: boolean
  pushManager: boolean
  notifications: boolean
  permission: NotificationPermission
  /** Opened from the home screen, as an installed app. */
  standalone: boolean
  /** An iPhone or an iPad, where only the installed app receives notifications. */
  appleMobile: boolean
}

/** The kinds a person receives, as the server writes them. */
export interface PushKinds {
  messages: boolean
  shares: boolean
  drops: boolean
}

export interface PushDevice {
  id: number
  name: string
  createdAt: string
  endpoint: string
}

export interface PushState {
  available: boolean
  publicKey: string | null
  kinds: PushKinds
  devices: PushDevice[]
}

export const pushPath = '/api/push'

export function pushAvailability(environment: PushEnvironment): PushAvailability {
  // Safari on an iPhone has no push manager in a tab: it appears once the app is added to the home screen and opened from there.
  if (environment.appleMobile && !environment.standalone && !environment.pushManager) {
    return 'needs-install'
  }

  if (!environment.serviceWorker || !environment.pushManager || !environment.notifications) {
    return 'unsupported'
  }

  return environment.permission === 'denied' ? 'denied' : 'ready'
}

export function currentEnvironment(): PushEnvironment {
  const notifications = 'Notification' in window
  return {
    serviceWorker: 'serviceWorker' in navigator,
    pushManager: 'PushManager' in window,
    notifications,
    permission: notifications ? Notification.permission : 'denied',
    standalone: window.matchMedia('(display-mode: standalone)').matches,
    appleMobile: isAppleMobile(navigator.userAgent, navigator.maxTouchPoints),
  }
}

/** The server's key, as <code>applicationServerKey</code> wants it. */
export function bytesOfKey(key: string): Uint8Array<ArrayBuffer> {
  const base64 = key.replaceAll('-', '+').replaceAll('_', '/').padEnd(Math.ceil(key.length / 4) * 4, '=')
  return Uint8Array.from(atob(base64), (character) => character.charCodeAt(0))
}

/** A name the person recognises in the list of their devices, such as "Firefox, Android". */
export function deviceNameOf(userAgent: string): string {
  const browser = /Edg\//.test(userAgent)
    ? 'Edge'
    : /Firefox\//.test(userAgent)
      ? 'Firefox'
      : /Chrome\//.test(userAgent)
        ? 'Chrome'
        : /Safari\//.test(userAgent)
          ? 'Safari'
          : null
  const system = /iPhone/.test(userAgent)
    ? 'iPhone'
    : /iPad/.test(userAgent)
      ? 'iPad'
      : /Android/.test(userAgent)
        ? 'Android'
        : /Windows/.test(userAgent)
          ? 'Windows'
          : /Mac OS X/.test(userAgent)
            ? 'macOS'
            : /Linux/.test(userAgent)
              ? 'Linux'
              : null
  if (browser === null) {
    return 'Browser'
  }

  return system === null ? browser : `${browser}, ${system}`
}

/** The subscription of this browser, or null when it has none. */
export async function currentSubscription(): Promise<PushSubscription | null> {
  // Not `ready`, which waits for a worker and never answers in a browser that has none, such as a private window.
  const registration = await navigator.serviceWorker.getRegistration()
  return (await registration?.pushManager.getSubscription()) ?? null
}

/**
 * Asks the person for permission, subscribes this browser with the server's key and gives the server the address and
 * keys. Returns false when the person refused.
 */
export async function subscribeThisDevice(api: ApiClient, publicKey: string): Promise<boolean> {
  if ((await Notification.requestPermission()) !== 'granted') {
    return false
  }

  const registration = await navigator.serviceWorker.ready
  const subscription = await registration.pushManager
    .subscribe({ userVisibleOnly: true, applicationServerKey: bytesOfKey(publicKey) })
    .catch((error: unknown) => {
      // The browser's own push service refused or cannot be reached. Its AbortError would read as a cancelled upload.
      throw error instanceof DOMException && error.name === 'AbortError' ? new Error(t('push.service-failed')) : error
    })
  const json = subscription.toJSON()
  await api.post(`${pushPath}/devices`, {
    endpoint: subscription.endpoint,
    publicKey: json.keys?.p256dh ?? '',
    authentication: json.keys?.auth ?? '',
    deviceName: deviceNameOf(navigator.userAgent),
  })
  return true
}

/**
 * Run before signing out: a shared or lost computer must not keep showing the account's messages. Does nothing in a
 * browser without push or without a subscription. One that blocks notifications may allow them again later.
 */
export async function forgetThisDevice(api: ApiClient): Promise<void> {
  const subscription = await subscriptionWherePossible()
  if (subscription === null) {
    return
  }

  // The browser forgets the account even when the server cannot be told: it is the browser that would show the messages.
  try {
    const { devices } = await api.get<PushState>(pushPath)
    await forgetOnServer(
      api,
      devices.find((device) => device.endpoint === subscription.endpoint),
    )
  } finally {
    await subscription.unsubscribe()
  }
}

/**
 * Run after signing in: a session that ended by itself leaves the browser subscribed for its account, which may be of
 * someone else. The messages of that account must not show to the person who signs in now.
 */
export async function dropForeignSubscription(api: ApiClient): Promise<void> {
  const subscription = await subscriptionWherePossible()
  if (subscription === null) {
    return
  }

  const { devices } = await api.get<PushState>(pushPath)
  if (!devices.some((device) => device.endpoint === subscription.endpoint)) {
    await subscription.unsubscribe()
  }
}

async function subscriptionWherePossible(): Promise<PushSubscription | null> {
  const availability = pushAvailability(currentEnvironment())
  return availability === 'ready' || availability === 'denied' ? currentSubscription() : null
}

/** Stops notifications on this browser, at the push service and on the server. */
export async function unsubscribeThisDevice(api: ApiClient, device: PushDevice | undefined): Promise<void> {
  const subscription = await currentSubscription()
  try {
    await forgetOnServer(api, device)
  } finally {
    await subscription?.unsubscribe()
  }
}

async function forgetOnServer(api: ApiClient, device: PushDevice | undefined): Promise<void> {
  if (device !== undefined) {
    await api.delete(`${pushPath}/devices/${device.id}`)
  }
}
