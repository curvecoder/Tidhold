import { describe, expect, it, vi } from 'vitest'
import { InstallPrompt, isAppleMobile } from './install.svelte'

const androidAgent = 'Mozilla/5.0 (Linux; Android 15; Pixel 9) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0 Mobile Safari/537.36'
const iphoneAgent = 'Mozilla/5.0 (iPhone; CPU iPhone OS 18_2 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.2 Mobile/15E148 Safari/604.1'
const macAgent = 'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.2 Safari/605.1.15'

function browser(userAgent = androidAgent, standalone = false, maxTouchPoints = 5) {
  return Object.assign(new EventTarget(), { userAgent, maxTouchPoints, standalone })
}

function promptEvent(outcome: 'accepted' | 'dismissed') {
  return Object.assign(new Event('beforeinstallprompt', { cancelable: true }), {
    prompt: vi.fn().mockResolvedValue(undefined),
    userChoice: Promise.resolve({ outcome }),
  })
}

describe('isAppleMobile', () => {
  it('isAppleMobile_WhenTheBrowserIsAnIphone_ReturnsTrue', () => {
    expect(isAppleMobile(iphoneAgent, 5)).toBe(true)
  })

  it('isAppleMobile_WhenAnIpadPresentsItselfAsAMac_ReturnsTrue', () => {
    expect(isAppleMobile(macAgent, 5)).toBe(true)
  })

  it('isAppleMobile_WhenTheBrowserIsAComputerOrAndroid_ReturnsFalse', () => {
    expect(isAppleMobile(macAgent, 0)).toBe(false)
    expect(isAppleMobile(androidAgent, 5)).toBe(false)
  })
})

describe('InstallPrompt', () => {
  it('offer_WhenTheBrowserOffersTheInstallation_IsInstall', () => {
    const window = browser()
    const install = new InstallPrompt(window)
    const stop = install.start()

    const event = promptEvent('accepted')
    window.dispatchEvent(event)

    expect(install.offer).toBe('install')
    expect(event.defaultPrevented).toBe(true)
    stop()
  })

  it('offer_WhenNothingIsOffered_IsNone', () => {
    const install = new InstallPrompt(browser())

    install.start()

    expect(install.offer).toBe('none')
  })

  it('offer_WhenAnIphoneShowsThePage_IsTheHomeScreenHint', () => {
    const install = new InstallPrompt(browser(iphoneAgent))

    install.start()

    expect(install.offer).toBe('apple-hint')
  })

  it('offer_WhenTheAppIsAlreadyInstalled_IsNone', () => {
    const window = browser(iphoneAgent, true)
    const install = new InstallPrompt(window)
    install.start()

    window.dispatchEvent(promptEvent('accepted'))

    expect(install.offer).toBe('none')
  })

  it('install_WhenThePersonAccepts_HidesTheOffer', async () => {
    const window = browser()
    const install = new InstallPrompt(window)
    install.start()
    const event = promptEvent('accepted')
    window.dispatchEvent(event)

    await install.install()

    expect(event.prompt).toHaveBeenCalledOnce()
    expect(install.offer).toBe('none')
  })

  it('install_WhenThePersonDeclines_HidesTheOfferUntilTheBrowserOffersAgain', async () => {
    const window = browser()
    const install = new InstallPrompt(window)
    install.start()
    window.dispatchEvent(promptEvent('dismissed'))

    await install.install()

    expect(install.offer).toBe('none')
  })

  it('offer_WhenTheBrowserReportsTheInstallation_IsNone', () => {
    const window = browser()
    const install = new InstallPrompt(window)
    install.start()
    window.dispatchEvent(promptEvent('accepted'))

    window.dispatchEvent(new Event('appinstalled'))

    expect(install.offer).toBe('none')
  })

  it('start_WhenStopped_ListensNoMore', () => {
    const window = browser()
    const install = new InstallPrompt(window)
    const stop = install.start()

    stop()
    window.dispatchEvent(promptEvent('accepted'))

    expect(install.offer).toBe('none')
  })
})
