import { spaceQuery } from './files'

/** True when the name ends with one of the extensions, compared without case. A name that is only an extension has none. */
export function hasExtension(name: string, extensions: readonly string[]): boolean {
  const dot = name.lastIndexOf('.')
  if (dot <= 0) {
    return false
  }

  const extension = name.slice(dot).toLowerCase()
  return extensions.some((item) => item.toLowerCase() === extension)
}

export function thumbnailUrl(path: string, share?: string): string {
  return `/api/files/thumbnail?path=${encodeURIComponent(path)}${spaceQuery(share, '&')}`
}

export function previewUrl(path: string, share?: string): string {
  return `/api/files/preview?path=${encodeURIComponent(path)}${spaceQuery(share, '&')}`
}
