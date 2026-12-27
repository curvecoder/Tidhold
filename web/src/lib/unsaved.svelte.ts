import { t } from './i18n.svelte'
import { PendingQuestion } from './questions.svelte'

/**
 * The text a screen holds and has not saved yet. Whatever would close that screen goes through <code>leave</code>, which
 * asks first: the application does it for every change of page, and the screens for what they open in its place.
 */
export class UnsavedWork {
  readonly questions = new PendingQuestion()
  #has: (() => boolean) | null = null

  /** Asks this function whether something is unsaved, until the returned one is called. */
  watch(has: () => boolean): () => void {
    this.#has = has
    return () => {
      if (this.#has === has) {
        this.#has = null
      }
    }
  }

  get any(): boolean {
    return this.#has?.() ?? false
  }

  /** Runs the action at once, or once the user agreed to lose what is not saved. */
  leave(action: () => unknown) {
    if (!this.any) {
      void action()
      return
    }

    this.questions.ask({
      title: t('editor.discard-confirm'),
      message: t('editor.discard-detail'),
      confirmLabel: t('editor.discard'),
      danger: true,
      run: () => {
        this.#has = null
        return action()
      },
    })
  }
}

/** The one text the application may hold unsaved. */
export const unsavedText = new UnsavedWork()
