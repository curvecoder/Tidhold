/** The event Chromium browsers fire when the app can be installed. It is not in the standard DOM types. */
interface InstallPromptEvent extends Event {
  prompt(): Promise<void>
  readonly userChoice: Promise<{ outcome: 'accepted' | 'dismissed' }>
}

/** What the browser tells about itself, and where it fires the installation events. */
export interface InstallEnvironment {
  readonly userAgent: string
  readonly maxTouchPoints: number
  /** Whether the page already runs as an installed app, in its own window. */
  readonly standalone: boolean
  addEventListener(type: string, listener: (event: Event) => void): void
  removeEventListener(type: string, listener: (event: Event) => void): void
}

/** What the account screen offers: a button, the steps for iPhone and iPad, or nothing. */
export type InstallOffer = 'install' | 'apple-hint' | 'none'

/** Safari on iPhone and iPad fires no installation event, so the person adds the app from the Share menu. */
export function isAppleMobile(userAgent: string, maxTouchPoints: number): boolean {
  // iPadOS asks for desktop sites and presents itself as a Mac. Only its touch screen tells it apart.
  return /iPhone|iPad|iPod/.test(userAgent) || (userAgent.includes('Macintosh') && maxTouchPoints > 1)
}

function isInstallPromptEvent(event: Event): event is InstallPromptEvent {
  return 'prompt' in event && typeof event.prompt === 'function'
}

/** Follows whether this browser can install the app, kept by the application so the offer survives a change of screen. */
export class InstallPrompt {
  offer = $state<InstallOffer>('none')
  #deferred: InstallPromptEvent | undefined

  constructor(private readonly environment: InstallEnvironment) {}

  start(): () => void {
    if (this.environment.standalone) {
      return () => undefined
    }

    if (isAppleMobile(this.environment.userAgent, this.environment.maxTouchPoints)) {
      this.offer = 'apple-hint'
    }

    const offered = (event: Event) => {
      if (!isInstallPromptEvent(event)) {
        return
      }

      // Without this the browser shows its own banner at a moment the person did not choose.
      event.preventDefault()
      this.#deferred = event
      this.offer = 'install'
    }
    const installed = () => {
      this.#deferred = undefined
      this.offer = 'none'
    }
    this.environment.addEventListener('beforeinstallprompt', offered)
    this.environment.addEventListener('appinstalled', installed)
    return () => {
      this.environment.removeEventListener('beforeinstallprompt', offered)
      this.environment.removeEventListener('appinstalled', installed)
    }
  }

  /** Opens the browser's installation dialog. The event can be used once, so the offer goes until the browser fires another. */
  async install(): Promise<void> {
    const deferred = this.#deferred
    if (deferred === undefined) {
      return
    }

    this.#deferred = undefined
    this.offer = 'none'
    await deferred.prompt()
    await deferred.userChoice
  }
}
