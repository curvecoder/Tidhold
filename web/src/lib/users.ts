import type { UserSummary } from './contracts'
import { formatDateTime } from './forms'
import { t, tn } from './i18n.svelte'

/** Whether an account can sign in, as the administration names it. */
export function userStatus(user: UserSummary): string {
  if (user.isDisabled) {
    return t('users.status.disabled')
  }

  if (user.invitationPending) {
    return t('users.status.invited')
  }

  return user.lockedUntil === null ? t('users.status.active') : t('users.status.locked', { date: formatDateTime(user.lockedUntil) })
}

/** The second factors of an account, or "None". */
export function secondFactors(user: UserSummary): string {
  const factors = [user.twoFactorEnabled ? t('users.authenticator-app') : '', user.passkeyCount > 0 ? tn('users.passkeys', user.passkeyCount) : '']
  return factors.filter(Boolean).join(', ') || t('users.none')
}

/** Whether there is a second factor an administrator can reset. */
export function hasSecondFactors(user: UserSummary): boolean {
  return user.twoFactorEnabled || user.passkeyCount > 0
}
