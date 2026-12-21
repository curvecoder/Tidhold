import { formatSize } from './files'
import type { LinkSummary } from './contracts'
import { t } from './i18n.svelte'

/** Address a visitor opens. Built from the interface's own origin, since the server does not know its public address (ADR 0010). */
export function publicLinkUrl(origin: string, token: string): string {
  return `${origin}/s/${encodeURIComponent(token)}`
}

/** Expiry, in ISO form, a number of days after now. */
export function expiryAfterDays(now: Date, days: number): string {
  return new Date(now.getTime() + days * 24 * 60 * 60 * 1000).toISOString()
}

/** Downloads of a link, with its limit when it has one. */
export function downloadsText(downloads: number, limit: number | null): string {
  return limit === null ? `${downloads}` : t('links.downloads-of', { downloads, limit })
}

/** What a link has been used for: the downloads of a link to read, the amount a drop link received of what it may receive. */
export function linkUseText(link: Pick<LinkSummary, 'downloads' | 'downloadLimit' | 'isDrop' | 'dropLimitBytes' | 'droppedBytes'>): string {
  return link.isDrop
    ? t('links.received-of', { received: formatSize(link.droppedBytes), limit: formatSize(link.dropLimitBytes ?? 0) })
    : downloadsText(link.downloads, link.downloadLimit)
}
