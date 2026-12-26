type ViewerHistory = Pick<History, 'state' | 'back'> & { pushState(state: unknown, unused: string): void }

const marker = 'openViewer'

function isOnViewerStep(history: ViewerHistory): boolean {
  const state: unknown = history.state
  return typeof state === 'object' && state !== null && marker in state
}

/**
 * Gives an open viewer its own step in the history. The Back button of a phone then closes the viewer. Without that step it
 * would leave the folder, or the whole installed app. Returns what to call when the viewer closes.
 */
export function closeOnBack(close: () => void, history: ViewerHistory = window.history, target: EventTarget = window): () => void {
  history.pushState({ [marker]: true }, '')
  target.addEventListener('popstate', close)
  return () => {
    target.removeEventListener('popstate', close)
    // After Back, or once another page is open, the step of the viewer is no longer the current one.
    if (isOnViewerStep(history)) {
      history.back()
    }
  }
}
