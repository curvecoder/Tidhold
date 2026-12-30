import type { TrashEntry } from './contracts'
import { parentOf } from './files'
import { t, tn } from './i18n.svelte'

/**
 * How often the trash on screen is read again. It is not a server setting: it only decides how soon this page shows what was
 * deleted elsewhere, by Tidhold Sync for example.
 */
export const trashRefreshMilliseconds = 15 * 1000

const day = 24 * 60 * 60 * 1000

/** When a trash entry is deleted for good, in words. Days are rounded, so 23 hours read as one day. */
export function expiryText(expiresAt: string, now: Date): string {
  const remaining = new Date(expiresAt).getTime() - now.getTime()
  if (remaining <= 0) {
    // The purge runs at an interval: an expired entry stays listed until its next pass.
    return t('trash.expired')
  }

  const days = Math.round(remaining / day)
  if (days === 0) {
    return t('trash.expires-today')
  }

  return tn('trash.expires-in', days)
}

/** Whether the entry is a calendar or an address book, which comes back to Calendars and contacts rather than to the files. */
export function isCollection(entry: TrashEntry): boolean {
  return entry.kind === 'calendar' || entry.kind === 'addressbook'
}

/** Where the entry was: its folder, or Calendars and contacts with the number of events or contacts it holds. */
export function placeText(entry: TrashEntry): string {
  if (isCollection(entry)) {
    return `${t('trash.calendars')} · ${tn(entry.kind === 'calendar' ? 'trash.events' : 'trash.contacts', entry.count ?? 0)}`
  }

  const folder = parentOf(entry.path ?? '')
  return folder === '' ? t('trash.your-files') : folder
}

/** What a delete for good removes, named for its confirmation. */
export function deletedWhat(entry: TrashEntry): string {
  switch (entry.kind) {
    case 'folder':
      return t('trash.folder-and-contents', { name: entry.name })
    case 'calendar':
      return t('trash.calendar-and-contents', { name: entry.name })
    case 'addressbook':
      return t('trash.addressbook-and-contents', { name: entry.name })
    default:
      return entry.name
  }
}
