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
