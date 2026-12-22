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
  // A service account has no sign-in, so there is nothing to protect with a second factor.
  if (user.isServiceAccount) {
    return '–'
  }

  const factors = [user.twoFactorEnabled ? t('users.authenticator-app') : '', user.passkeyCount > 0 ? tn('users.passkeys', user.passkeyCount) : '']
  return factors.filter(Boolean).join(', ') || t('users.none')
}

/** Whether there is a second factor an administrator can reset. */
export function hasSecondFactors(user: UserSummary): boolean {
  return user.twoFactorEnabled || user.passkeyCount > 0
}

/** The parts of the details panel that make sense for the account: a service account has no role, password, limits or second factors. */
export interface PanelParts {
  role: boolean
  password: boolean
  limits: boolean
  secondFactors: boolean
  serviceTokens: boolean
}

export function panelParts(user: UserSummary): PanelParts {
  const person = !user.isServiceAccount
  return { role: person, password: person, limits: person, secondFactors: person, serviceTokens: user.isServiceAccount }
}

/** How many API tokens the account holds, as the details panel says it. */
export function apiTokensText(user: UserSummary): string {
  return t('users.api-tokens', { count: user.apiTokenCount })
}

/** The name that identifies the account in a sentence: a service account has a generated user name nobody types. */
export function accountLabel(user: UserSummary): string {
  return user.isServiceAccount ? user.displayName : user.userName
}
