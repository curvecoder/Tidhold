import { needsReauthentication } from './settings'
import type { Task } from './task.svelte'

/**
 * Holds a sensitive change the server refused until the password and second factor are typed again (ADR 0037), and sends it
 * again once they are.
 */
export class Reauthentication {
  waiting = $state(false)
  #work: (() => Promise<void>) | null = null

  constructor(private readonly task: Task) {}

  /** Runs a change. False when it failed, or when it waits for the dialog. */
  async run(work: () => Promise<void>): Promise<boolean> {
    let refused = false
    const done = await this.task.run(async () => {
      try {
        await work()
      } catch (error) {
        if (!needsReauthentication(error)) {
          throw error
        }

        refused = true
      }
    })
    if (refused) {
      this.#work = work
      this.waiting = true
    }

    return done && !refused
  }

  async confirmed(): Promise<void> {
    const work = this.#work
    this.cancel()
    if (work !== null) {
      await this.run(work)
    }
  }

  cancel() {
    this.#work = null
    this.waiting = false
  }
}
