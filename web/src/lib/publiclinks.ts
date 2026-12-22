import type { LinkOverviewEntry } from './contracts'
import { parentOf } from './files'

/** Whether a link still opens: expired by the server's clock, or used up by its download limit or the amount it may receive. */
export type LinkState = 'active' | 'used-up' | 'expired'

/** Which links the page shows. Working links include those used up, which still exist until they expire. */
export type LinkFilter = 'all' | 'working' | 'expired'

const minute = 60 * 1000
const day = 24 * 60 * minute
const stateOrder: Record<LinkState, number> = { active: 0, 'used-up': 1, expired: 2 }
const isoDay = /^(\d{4})-(\d{2})-(\d{2})$/

export function linkState(link: LinkOverviewEntry): LinkState {
  if (link.expired) {
    return 'expired'
  }

  const usedUp = link.isDrop
    ? link.dropLimitBytes !== null && link.droppedBytes >= link.dropLimitBytes
    : link.downloadLimit !== null && link.downloads >= link.downloadLimit
  return usedUp ? 'used-up' : 'active'
}

/**
 * Working links first, the one that expires soonest at the top, since it is the one to extend. Expired links follow, the one
 * that expired last first.
 */
export function sortLinks(links: readonly LinkOverviewEntry[]): LinkOverviewEntry[] {
  return [...links].sort((left, right) => {
    const byState = stateOrder[linkState(left)] - stateOrder[linkState(right)]
    if (byState !== 0) {
      return byState
    }

    const byExpiry = Date.parse(left.expiresAt) - Date.parse(right.expiresAt)
    return left.expired ? -byExpiry : byExpiry
  })
}

export function filterLinks(links: readonly LinkOverviewEntry[], filter: LinkFilter): LinkOverviewEntry[] {
  switch (filter) {
    case 'working':
      return links.filter((link) => !link.expired)
    case 'expired':
      return links.filter((link) => link.expired)
    default:
      return [...links]
  }
}

/** The folder the link's target opens in: a folder link opens the folder itself, a file link the folder that holds the file. */
export function targetFolder(link: Pick<LinkOverviewEntry, 'path' | 'isFolder'>): string {
  return link.isFolder ? link.path : parentOf(link.path)
}

/** The days a date field offers for a new expiry, in the reader's time zone: from tomorrow to the longest lifetime. */
export function expiryDateBounds(now: Date, maximumDays: number): { min: string; max: string } {
  return { min: dayOf(addDays(now, 1)), max: dayOf(addDays(now, maximumDays)) }
}

/**
 * The expiry for a day chosen in a date field: that day at the current time, so that the last day offered gives the full
 * longest lifetime. Kept a minute inside it, so that a clock slightly ahead of the server's is not refused. Nothing when the
 * day is outside the bounds.
 */
export function expiryOnDate(date: string, now: Date, maximumDays: number): string | null {
  const parts = isoDay.exec(date)
  const bounds = expiryDateBounds(now, maximumDays)
  if (parts === null || date < bounds.min || date > bounds.max) {
    return null
  }

  const chosen = new Date(Number(parts[1]), Number(parts[2]) - 1, Number(parts[3]), now.getHours(), now.getMinutes(), now.getSeconds())
  const latest = now.getTime() + maximumDays * day - minute
  return new Date(Math.min(chosen.getTime(), latest)).toISOString()
}

/** The day the field proposes: the default lifetime after the current expiry, or after today for an expired link. */
export function proposedExpiryDate(expiresAt: string, now: Date, defaultDays: number, maximumDays: number): string {
  const from = new Date(Math.max(Date.parse(expiresAt), now.getTime()))
  const proposed = dayOf(addDays(from, defaultDays))
  const bounds = expiryDateBounds(now, maximumDays)
  return proposed > bounds.max ? bounds.max : proposed
}

// Calendar days in the reader's time zone, so that a change of summer time does not move the day.
function addDays(date: Date, days: number): Date {
  return new Date(date.getFullYear(), date.getMonth(), date.getDate() + days, date.getHours(), date.getMinutes(), date.getSeconds())
}

function dayOf(date: Date): string {
  const pad = (value: number) => String(value).padStart(2, '0')
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`
}
