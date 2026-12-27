/**
 * Shows a native modal dialog, which keeps the keyboard and screen readers off the page behind it. Returns what to call when
 * it is taken away: the focus goes back to what had it, as the browser does when the dialog closes by itself.
 */
export function openModal(dialog: HTMLDialogElement | undefined): () => void {
  const opener = document.activeElement instanceof HTMLElement ? document.activeElement : null
  dialog?.showModal()
  return () => opener?.focus()
}
