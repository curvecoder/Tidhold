import type { SettingView } from './contracts'
import { formatSize } from './files'
import { t } from './i18n.svelte'

const factors: Record<string, number> = { kb: 1024, mb: 1024 ** 2, gb: 1024 ** 3, tb: 1024 ** 4 }

/**
 * A storage limit typed by an administrator: empty follows the default (null), 0 means no limit, and a number is in GB
 * unless it names KB, MB, GB or TB. Undefined when the text is not a limit.
 */
export function parseLimit(text: string): number | null | undefined {
  const trimmed = text.trim()
  if (trimmed === '') {
    return null
  }

  const match = /^(\d+(?:[.,]\d+)?)\s*([kmgt]b)?$/i.exec(trimmed)
  if (!match) {
    return undefined
  }

  const value = Number(match[1].replace(',', '.'))
  return Math.round(value * factors[(match[2] ?? 'gb').toLowerCase()])
}

/** What an account uses, with its limit when it has one. */
export function usageText(used: number, limit: number | null, locale?: string): string {
  return limit === null
    ? t('quotas.used', { size: formatSize(used, locale) })
    : t('quotas.used-of', { used: formatSize(used, locale), limit: formatSize(limit, locale) })
}

/**
 * How full the storage gauge of the side bar is, in percent. Null when the account has no limit, so the gauge shows only
 * what is used. A little use still shows as 1 %, or the bar would look empty while files take room.
 */
export function usedShare(used: number, limit: number | null): number | null {
  if (limit === null || limit <= 0) {
    return null
  }

  if (used <= 0) {
    return 0
  }

  return Math.min(100, Math.max(1, Math.round((used / limit) * 100)))
}

/** An account's own limit as the administration shows it. */
export function limitSetting(quota: number | null, locale?: string): string {
  if (quota === null) {
    return t('quotas.default')
  }

  return quota === 0 ? t('quotas.no-limit') : formatSize(quota, locale)
}

/** The units the storage limit field offers, largest last. */
export const limitUnits = ['MB', 'GB', 'TB'] as const

export type LimitUnit = (typeof limitUnits)[number]

/**
 * An account's own limit as the two fields of the form show it: empty follows the default and 0 means no limit. The
 * largest unit that keeps a whole number wins, so 1.5 GB reads 1536 MB rather than a rounded figure.
 */
export function limitFields(quota: number | null): { amount: string; unit: LimitUnit } {
  if (quota === null || quota === 0) {
    return { amount: quota === null ? '' : '0', unit: 'GB' }
  }

  const unit = [...limitUnits].reverse().find((candidate) => quota % factors[candidate.toLowerCase()] === 0) ?? 'MB'
  const amount = Math.round((quota / factors[unit.toLowerCase()]) * 100) / 100
  return { amount: amount.toString(), unit }
}

/** The limit the two fields of the form describe, with the rules of parseLimit. Undefined when the amount is not a number. */
export function limitFromFields(amount: string, unit: LimitUnit): number | null | undefined {
  const trimmed = amount.trim()
  if (trimmed === '') {
    return null
  }

  return /^\d+(?:[.,]\d+)?$/.test(trimmed) ? parseLimit(`${trimmed} ${unit}`) : undefined
}

/** An account's own requests per window: empty follows the global limit (null), otherwise a whole number from 1. */
export function parseRequestLimit(text: string): number | null | undefined {
  const trimmed = text.trim()
  if (trimmed === '') {
    return null
  }

  return /^\d+$/.test(trimmed) && Number(trimmed) >= 1 ? Number(trimmed) : undefined
}

/** The limits an account follows when it has none of its own, read from the server settings. Null when a setting is not listed. */
export function accountDefaults(settings: SettingView[]): { quotaBytes: number | null; permits: number | null } {
  const read = (key: string) => {
    const setting = settings.find((candidate) => candidate.key === key)
    const text = setting?.value ?? setting?.defaultValue
    return text === null || text === undefined || text.trim() === '' || Number.isNaN(Number(text)) ? null : Number(text)
  }

  return { quotaBytes: read('Tidhold:Quotas:DefaultBytes'), permits: read('Tidhold:RateLimiting:PermitLimit') }
}
