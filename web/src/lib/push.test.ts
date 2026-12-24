import { describe, expect, it } from 'vitest'
import { bytesOfKey, deviceNameOf, pushAvailability, type PushEnvironment } from './push'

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
