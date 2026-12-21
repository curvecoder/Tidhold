import { currentLanguage } from './i18n.svelte'

/** Submit handler that keeps the browser on the page and runs the screen's own request instead. */
export function onSubmit(handler: () => Promise<void>): (event: SubmitEvent) => void {
  return (event) => {
    event.preventDefault()
    void handler()
  }
}

/** A date and time from the server, in the reader's language and time zone unless given. */
export function formatDateTime(iso: string, locale: string = currentLanguage(), timeZone?: string): string {
  return new Intl.DateTimeFormat(locale, { dateStyle: 'medium', timeStyle: 'short', timeZone }).format(new Date(iso))
}
