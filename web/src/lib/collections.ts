import type { OwnedCollection } from './contracts'

/**
 * The address to give a calendar or contacts app: the principal of the signed-in account, from which it finds the
 * calendars and the address books (ADR 0045). The interface is served from the root of the site, like WebDAV.
 */
export function pimAddress(origin: string): string {
  return `${origin}/dav-principal/`
}

/** The full address of one calendar or address book, for the apps that ask for it rather than for the server. */
export function collectionAddress(origin: string, href: string): string {
  return `${origin}${href}`
}

/** The calendars first, then the address books, each sorted by name. */
export function groupByKind(collections: readonly OwnedCollection[]): OwnedCollection[] {
  const rank = (collection: OwnedCollection) => (collection.kind === 'calendar' ? 0 : 1)
  return [...collections].sort((first, second) => rank(first) - rank(second) || first.name.localeCompare(second.name))
}

/** The files the picker offers when a file is imported into a calendar or an address book. */
export function importAccept(kind: OwnedCollection['kind']): string {
  return kind === 'calendar' ? '.ics,.ical,.ifb,text/calendar' : '.vcf,.vcard,text/vcard,text/x-vcard'
}

const importReasons = ['not-valid', 'unsupported-component', 'unsupported-version', 'too-large', 'duplicate-uid', 'occurrence-only']

/** The text key of the reason the server gives for an object it did not import. A reason it adds later reads as not valid. */
export function importReasonKey(reason: string): string {
  return `calendars.import.reason.${importReasons.includes(reason) ? reason : 'not-valid'}`
}
