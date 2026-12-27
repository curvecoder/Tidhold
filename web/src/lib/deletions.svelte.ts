import { SvelteMap } from 'svelte/reactivity'
import { describeError } from './api'

/**
 * The deletions of one kind, known to the page whichever screen is open. A folder with many files takes a while: the screen
 * shows it, the same deletion cannot start twice, and a refusal is still told to a user who went elsewhere meanwhile.
 */
export class Deletions {
  readonly #running = new SvelteMap<string, string>()
  #user = 0

  readonly #refusals = new SvelteMap<string, string>()

  /** What was refused and why, until it is tried again or the screen that showed it closes. */
  get errors(): string[] {
    return [...this.#refusals.values()]
  }

  /** Reads the list of the open screen again. An entry stays held until then, or its buttons would come back for a moment. */
  onEnd: (() => Promise<void>) | null = null

  /** Names of what is being deleted. */
  get names(): string[] {
    return [...this.#running.values()]
  }

  has(key: string): boolean {
    return this.#running.has(key)
  }

  /** Runs the deletion and tells whether it succeeded. False without running it when the same one runs already. */
  async run(key: string, name: string, work: () => Promise<unknown>): Promise<boolean> {
    if (this.#running.has(key)) {
      return false
    }

    const user = this.#user
    this.#running.set(key, name)
    this.#refusals.delete(key)
    let message = ''
    try {
      await work()
    } catch (error) {
      message = describeError(error)
    }

    if (user === this.#user) {
      if (message !== '') {
        this.#refusals.set(key, name === '' ? message : `${name}: ${message}`)
      }

      await this.onEnd?.()
      this.#release(key, user)
    }

    return message === ''
  }

  forgetErrors() {
    this.#refusals.clear()
  }

  /** Forgets everything at sign-out: the next user must not see what the previous one was deleting. */
  reset() {
    this.#user++
    this.#running.clear()
    this.#refusals.clear()
  }

  #release(key: string, user: number) {
    if (user === this.#user) {
      this.#running.delete(key)
    }
  }
}

/** Key of the deletion of the whole trash, which no entry has as identifier. */
export const wholeTrash = 'all'

/** Files and folders on their way to the trash. */
export const fileDeletions = new Deletions()

/** Entries of the trash deleted for good, which stay listed meanwhile. */
export const trashDeletions = new Deletions()
