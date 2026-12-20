const day = 24 * 60 * 60 * 1000

/** When a trash entry is deleted for good, in words; days are rounded, so 23 hours read as one day. */
export function expiryText(expiresAt: string, now: Date): string {
  const remaining = new Date(expiresAt).getTime() - now.getTime()
  if (remaining <= 0) {
    // The purge runs at an interval: an expired entry stays listed until its next pass.
    return 'Deleted for good at the next clean-up'
  }

  const days = Math.round(remaining / day)
  if (days === 0) {
    return 'Deleted for good within a day'
  }

  return `Deleted for good in ${days} ${days === 1 ? 'day' : 'days'}`
}
