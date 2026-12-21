import { spaceQuery } from './files'

/** How the browser shows a file in the viewer, read from the content type the server sends it with. */
export type MediaKind = 'image' | 'video' | 'audio'

/** A file the viewer shows, with its path in the space being browsed. */
export type MediaItem = { name: string; path: string; kind: MediaKind }

/** How a folder is shown: rows with details, or a grid of thumbnails. */
export type FilesView = 'list' | 'gallery'

/** The key under which the browser remembers the chosen view. */
export const viewStorageKey = 'tidhold.files.view'

// A move shorter than this is a tap, and a mostly vertical one is a scroll of the page.
const swipeMinimumPixels = 48

export function mediaKind(name: string, types: Readonly<Record<string, string>>): MediaKind | null {
  const dot = name.lastIndexOf('.')
  if (dot <= 0) {
    return null
  }

  const extension = name.slice(dot).toLowerCase()
  const type = Object.entries(types).find(([key]) => key.toLowerCase() === extension)?.[1] ?? ''
  const kind = type.split('/')[0]
  return kind === 'image' || kind === 'video' || kind === 'audio' ? kind : null
}

export function mediaUrl(path: string, share?: string): string {
  return `/api/files/media?path=${encodeURIComponent(path)}${spaceQuery(share, '&')}`
}

/** The next position in the viewer. It stops at the first and the last file instead of going round. */
export function stepIndex(index: number, delta: number, count: number): number {
  return Math.min(Math.max(index + delta, 0), count - 1)
}

/** 1 for the next file when the finger moves left, -1 for the previous one, 0 for a tap or a scroll. */
export function swipeStep(dx: number, dy: number): number {
  if (Math.abs(dx) < swipeMinimumPixels || Math.abs(dy) > Math.abs(dx)) {
    return 0
  }

  return dx < 0 ? 1 : -1
}

export function readView(stored: string | null): FilesView {
  return stored === 'gallery' ? 'gallery' : 'list'
}
