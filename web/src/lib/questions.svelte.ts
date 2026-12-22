/** A question asked in the app's own dialog before an action that removes or cuts something. */
export type Question = { title: string; message: string; confirmLabel: string; danger: boolean; run: () => unknown }

/** The question a screen is asking, if any, and the action its answer runs. */
export class PendingQuestion {
  current = $state<Question | null>(null)

  ask(question: Question) {
    this.current = question
  }

  cancel() {
    this.current = null
  }

  /**
   * Closes the dialog before the action runs: the focus goes back to the button that asked, and the screen shows the
   * progress and any failure of the action itself, as it did after the browser's confirmation.
   */
  async answer(): Promise<void> {
    const question = this.current
    if (question === null) {
      return
    }

    this.current = null
    await question.run()
  }
}
