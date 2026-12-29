import { afterEach, describe, expect, it, vi } from 'vitest'
import { describeError, type ApiClient } from './api'
import { bytesOfKey, currentSubscription, deviceNameOf, dropForeignSubscription, forgetThisDevice, pushAvailability, subscribeThisDevice, unsubscribeThisDevice, type PushEnvironment } from './push'

const ready: PushEnvironment = {
  serviceWorker: true,
  pushManager: true,
  notifications: true,
  permission: 'default',
  standalone: false,
  appleMobile: false,
}

describe('pushAvailability', () => {
  it('is ready in a browser that has push and has not refused it', () => {
    expect(pushAvailability(ready)).toBe('ready')
  })

  it('is unsupported without a service worker or a push manager', () => {
    expect(pushAvailability({ ...ready, serviceWorker: false })).toBe('unsupported')
    expect(pushAvailability({ ...ready, pushManager: false })).toBe('unsupported')
  })

  it('asks to add the app to the home screen on an iPhone that opened it in Safari', () => {
    expect(pushAvailability({ ...ready, pushManager: false, appleMobile: true })).toBe('needs-install')
    expect(pushAvailability({ ...ready, appleMobile: true, standalone: true })).toBe('ready')
  })

  it('says notifications are blocked once the person refused them', () => {
    expect(pushAvailability({ ...ready, permission: 'denied' })).toBe('denied')
  })
})

describe('bytesOfKey', () => {
  it('reads a base64url key without padding', () => {
    expect([...bytesOfKey('BAEC_-8')]).toEqual([4, 1, 2, 255, 239])
  })
})

describe('deviceNameOf', () => {
  it('names the browser and the system', () => {
    expect(deviceNameOf('Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Mobile Safari/537.36')).toBe('Chrome, Android')
    expect(deviceNameOf('Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:133.0) Gecko/20100101 Firefox/133.0')).toBe('Firefox, Windows')
    expect(deviceNameOf('Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.1 Mobile/15E148 Safari/604.1')).toBe('Safari, iPhone')
    expect(deviceNameOf('Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36 Edg/131.0')).toBe('Edge, Windows')
  })

  it('falls back to a plain name for a browser it does not know', () => {
    expect(deviceNameOf('curl/8.0')).toBe('Browser')
  })
})

describe('the subscription of this browser', () => {
  afterEach(() => vi.unstubAllGlobals())

  function browserWith(subscription: { endpoint: string; unsubscribe: () => Promise<boolean> } | null, registered = true, permission = 'granted') {
    const registration = { pushManager: { getSubscription: () => Promise.resolve(subscription) } }
    vi.stubGlobal('navigator', {
      userAgent: 'Firefox/140 Windows',
      serviceWorker: {
        // As in a browser: it answers only once a worker is there.
        ready: registered ? Promise.resolve(registration) : new Promise(() => undefined),
        getRegistration: () => Promise.resolve(registered ? registration : undefined),
      },
    })
    const matchMedia = () => ({ matches: false })
    vi.stubGlobal('window', { Notification: {}, PushManager: {}, matchMedia })
    vi.stubGlobal('Notification', { permission })
  }

  it('is none, at once, in a browser without a service worker', async () => {
    browserWith(null, false)

    const answer = await Promise.race([currentSubscription(), new Promise((resolve) => setTimeout(() => resolve('still waiting'), 200))])

    expect(answer).toBeNull()
  })

  it('explains that the push service of the browser refused, rather than an upload', async () => {
    vi.stubGlobal('Notification', { requestPermission: () => Promise.resolve('granted') })
    const subscribe = () => Promise.reject(new DOMException('Registration failed - push service error', 'AbortError'))
    vi.stubGlobal('navigator', { serviceWorker: { ready: Promise.resolve({ pushManager: { subscribe } }) }, userAgent: 'Firefox' })
    const api = { post: vi.fn() } as unknown as ApiClient

    const failure = await subscribeThisDevice(api, 'BA').catch((error: unknown) => describeError(error))

    expect(failure).toContain('notification service')
  })

  it('ends when signing out even though the server cannot be told', async () => {
    const unsubscribe = vi.fn(() => Promise.resolve(true))
    browserWith({ endpoint: 'https://push.example/1', unsubscribe })
    const api = { get: () => Promise.reject(new Error('unreachable')) } as unknown as ApiClient

    await expect(forgetThisDevice(api)).rejects.toThrow('unreachable')

    expect(unsubscribe).toHaveBeenCalledOnce()
  })

  it('ends when signing out of a browser that blocks notifications', async () => {
    const unsubscribe = vi.fn(() => Promise.resolve(true))
    browserWith({ endpoint: 'https://push.example/1', unsubscribe }, true, 'denied')
    const api = { get: () => Promise.resolve({ devices: [] }) } as unknown as ApiClient

    await forgetThisDevice(api)

    expect(unsubscribe).toHaveBeenCalledOnce()
  })

  it.each([
    ['ends when it belongs to another account', 'https://push.example/other', 1],
    ['stays when it belongs to the account', 'https://push.example/1', 0],
  ])('%s', async (_, known, times) => {
    const unsubscribe = vi.fn(() => Promise.resolve(true))
    browserWith({ endpoint: 'https://push.example/1', unsubscribe })
    const api = { get: () => Promise.resolve({ devices: [{ id: 1, endpoint: known }] }) } as unknown as ApiClient

    await dropForeignSubscription(api)

    expect(unsubscribe).toHaveBeenCalledTimes(times)
  })

  it('ends when turned off even though the server refuses', async () => {
    const unsubscribe = vi.fn(() => Promise.resolve(true))
    browserWith({ endpoint: 'https://push.example/1', unsubscribe })
    const api = { delete: () => Promise.reject(new Error('refused')) } as unknown as ApiClient

    await expect(unsubscribeThisDevice(api, { id: 1, name: 'Firefox', createdAt: '', endpoint: 'https://push.example/1' })).rejects.toThrow('refused')

    expect(unsubscribe).toHaveBeenCalledOnce()
  })
})
