import { t, tn } from './i18n.svelte'

const day = 24 * 60 * 60 * 1000

/** When a trash entry is deleted for good, in words. Days are rounded, so 23 hours read as one day. */
export function expiryText(expiresAt: string, now: Date): string {
  const remaining = new Date(expiresAt).getTime() - now.getTime()
  if (remaining <= 0) {
    // The purge runs at an interval: an expired entry stays listed until its next pass.
    return t('trash.expired')
  }

  const days = Math.round(remaining / day)
  if (days === 0) {
    return t('trash.expires-today')
  }

  return tn('trash.expires-in', days)
}
