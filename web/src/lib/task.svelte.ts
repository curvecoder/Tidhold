import { describeError } from './api'

/** One action of a screen (a form, a button): whether it runs, and the message of its last failure. */
export class Task {
  busy = $state(false)
  error = $state('')

  /** Runs the work, keeps the failure message for the screen, and tells whether it succeeded. */
  async run(work: () => Promise<void>): Promise<boolean> {
    this.busy = true
    this.error = ''
    try {
      await work()
      return true
    } catch (error) {
      this.error = describeError(error)
      return false
    } finally {
      this.busy = false
    }
  }
}
