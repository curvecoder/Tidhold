import type { SearchResult } from './contracts'
import { parentOf } from './files'
import type { Route } from './router'

/** The folder to open for a result: the folder itself, or the one that holds the file, in its share when it has one. */
export function folderRouteOf(result: SearchResult): Route {
  const path = result.isFolder ? result.path : parentOf(result.path)
  return result.share === null ? { name: 'files', path } : { name: 'files', path, share: result.share }
}

/** Where the result is, for the list: the folder that holds it, below the home or the shared folder. */
export function placeOf(result: SearchResult, homeName: string): string {
  const parent = parentOf(result.path)
  const top = result.share === null ? homeName : `${result.shareName ?? ''} (${result.ownerName ?? ''})`
  return parent === '' ? top : `${top} / ${parent}`
}
