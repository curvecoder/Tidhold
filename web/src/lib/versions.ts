import { spaceQuery } from './files'

/** The versions of the file at a path, in the user's home or in a share. */
export function versionsUrl(path: string, share?: string): string {
  return `/api/files/versions?path=${encodeURIComponent(path)}${spaceQuery(share, '&')}`
}

/** The content of a version, downloaded through the file it belongs to: its id alone opens nothing. */
export function versionContentUrl(id: string, path: string, share?: string): string {
  return versionUrl(id, path, share, 'content')
}

/** A version itself, or one of its actions. */
export function versionUrl(id: string, path: string, share?: string, action?: 'restore' | 'content'): string {
  const tail = action === undefined ? '' : `/${action}`
  return `/api/files/versions/${encodeURIComponent(id)}${tail}?path=${encodeURIComponent(path)}${spaceQuery(share, '&')}`
}
