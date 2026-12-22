import type { ApiToken } from './contracts'
import { t } from './i18n.svelte'

/** The rights a token can carry, in the order the form lists them. */
export const allScopes = ['files:read', 'files:write', 'shares:read', 'chat:read', 'chat:write', 'status:read'] as const

/** The right of a monitoring token. It is for administrators and goes alone. */
export const monitoringScope = 'status:read'

/** The rights a service account can be given. */
export const serviceScopes: readonly string[] = ['chat:read', 'chat:write']

/** The rights the form offers: the monitoring right is for administrators. */
export function offeredScopes(isAdministrator: boolean): string[] {
  return allScopes.filter((scope) => isAdministrator || scope !== monitoringScope)
}

/**
 * The rights ticked after one box changes. A monitoring token carries its right alone, so ticking it clears the others and
 * ticking another right clears it.
 */
export function withScope(selected: readonly string[], scope: string, checked: boolean): string[] {
  if (!checked) {
    return selected.filter((entry) => entry !== scope)
  }

  const kept = scope === monitoringScope ? [] : selected.filter((entry) => entry !== monitoringScope)
  return allScopes.filter((entry) => entry === scope || kept.includes(entry))
}

/** The translation key of the sentence that says what a right allows. */
export function scopeLabelKey(scope: string): string {
  return `api-tokens.scope.${scope.replace(':', '-')}`
}

/** The networks typed one per line, trimmed, without blank lines or repeats. */
export function parseNetworks(text: string): string[] {
  const lines = text.split(/\r?\n/).map((line) => line.trim())
  return [...new Set(lines.filter((line) => line !== ''))]
}

export function scopesText(scopes: readonly string[]): string {
  return scopes.join(', ')
}

export function networksText(networks: readonly string[]): string {
  return networks.length === 0 ? t('api-tokens.any-network') : networks.join(', ')
}

export function newestFirst(tokens: readonly ApiToken[]): ApiToken[] {
  return [...tokens].sort((first, second) => Date.parse(second.createdAt) - Date.parse(first.createdAt))
}

/** The lifetime the form proposes, in days. */
export const defaultLifetimeDays = 90
