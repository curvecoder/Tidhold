import { parentOf } from './files'

/** The file or folder being moved, by its path in its space. */
export interface MovedItem {
  path: string
  isFolder: boolean
}

/** Whether a folder is inside the moved folder, or is that folder: a folder cannot go inside itself. */
function isWithin(folder: string, item: MovedItem): boolean {
  return item.isFolder && (folder === item.path || folder.startsWith(`${item.path}/`))
}

/** Whether the item may go into the folder: not where it already is, and never into itself or its own subfolders. */
export function canMoveInto(target: string, item: MovedItem): boolean {
  return target !== parentOf(item.path) && !isWithin(target, item)
}

/** Whether the picker offers to open a folder: the moved folder is shown but cannot be entered. */
export function canOpenWhileMoving(folder: string, item: MovedItem): boolean {
  return !isWithin(folder, item)
}
