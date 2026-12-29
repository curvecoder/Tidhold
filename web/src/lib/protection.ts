import type { ProtectedFolder } from './contracts'

/** The protected folder that is this path or holds it, or none. Protected folders do not nest (ADR 0076). */
export function protectionOf(folders: readonly ProtectedFolder[], path: string): ProtectedFolder | undefined {
  return folders.find((folder) => path === folder.path || path.startsWith(`${folder.path}/`))
}

/** Whether the files of the folder can be changed for now. The server tells, whatever the clock of this device says. */
export function isUnlocked(folder: ProtectedFolder): boolean {
  return folder.unlockedUntil !== null
}

/** Whether a locked folder stands below this path, which keeps it from being renamed, moved or deleted. */
export function holdsLocked(folders: readonly ProtectedFolder[], path: string): boolean {
  return folders.some((folder) => !isUnlocked(folder) && folder.path.startsWith(`${path}/`))
}

// The clock of the device may be ahead of the server's: asking again must stay rare until the folder is really locked.
const shortestWait = 10_000

/** How long to wait before the page is read again, in milliseconds, or null while no folder is unlocked. */
export function untilNextLock(folders: readonly ProtectedFolder[], now: number, unlockSeconds: number): number | null {
  const ends = folders.flatMap((folder) => (folder.unlockedUntil === null ? [] : [Date.parse(folder.unlockedUntil)]))
  return ends.length === 0 ? null : Math.min(Math.max(Math.min(...ends) - now, shortestWait), Math.max(unlockSeconds * 1000, shortestWait))
}
