import type { AppPassword } from './contracts'

/** The address to give a WebDAV client. The interface is served from the root of the site, like public links. */
export function davAddress(origin: string): string {
  return `${origin}/dav/`
}

export function davSharesAddress(origin: string): string {
  return `${origin}/dav-shares/`
}

export function newestFirst(passwords: readonly AppPassword[]): AppPassword[] {
  return [...passwords].sort((first, second) => Date.parse(second.createdAt) - Date.parse(first.createdAt))
}
