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

/** An account's own limit as the administration shows it. */
export function limitSetting(quota: number | null, locale?: string): string {
  if (quota === null) {
    return t('quotas.default')
  }

  return quota === 0 ? t('quotas.no-limit') : formatSize(quota, locale)
}
