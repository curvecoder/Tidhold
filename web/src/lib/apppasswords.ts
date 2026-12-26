import type { AppPassword } from './contracts'

/** The address to give a WebDAV client. The interface is served from the root of the site, like public links. */
export function davAddress(origin: string): string {
  return `${origin}/dav/`
}

/** The address of one file, for apps such as KeePass that ask for the file and not for the server. */
export function davFileAddress(origin: string, file: string): string {
  return `${davAddress(origin)}${encodeURIComponent(file)}`
}

export function davSharesAddress(origin: string): string {
  return `${origin}/dav-shares/`
}

export function newestFirst(passwords: readonly AppPassword[]): AppPassword[] {
  return [...passwords].sort((first, second) => Date.parse(second.createdAt) - Date.parse(first.createdAt))
}
