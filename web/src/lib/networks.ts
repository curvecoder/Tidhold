import type { BlockedNetworkSummary } from './contracts'

type Translate = (key: string, values?: Record<string, string | number>) => string

// .NET writes a TimeSpan as [d.]hh:mm:ss[.fffffff]: days only when there are some.
const timeSpanPattern = /^(?:(\d+)\.)?(\d{1,2}):(\d{2}):(\d{2})(?:\.\d+)?$/

/** Hours in a TimeSpan as the server writes it, such as 1.00:00:00 or 12:00:00, or null for another text. */
export function timeSpanHours(span: string): number | null {
  const parts = timeSpanPattern.exec(span)
  if (parts === null) {
    return null
  }

  const [, days, hours, minutes, seconds] = parts
  return Number(days ?? 0) * 24 + Number(hours) + Number(minutes) / 60 + Number(seconds) / 3600
}

/** What the reason column shows: the administrator's reason, or the lockouts behind an automatic ban. */
export function blockReason(entry: BlockedNetworkSummary, t: Translate): string {
  if (!entry.automatic || entry.lockouts === null || entry.lockoutWindow === null) {
    return entry.reason
  }

  const hours = timeSpanHours(entry.lockoutWindow)
  return t('block-list.automatic-reason', { lockouts: entry.lockouts, hours: hours === null ? entry.lockoutWindow : Math.round(hours * 10) / 10 })
}

/** The list with one more network, unless it is blank or already there. */
export function withNetwork(networks: string[], network: string): string[] {
  const added = network.trim()
  return added === '' || networks.includes(added) ? networks : [...networks, added]
}

/** The list without one network. */
export function withoutNetwork(networks: string[], network: string): string[] {
  return networks.filter((entry) => entry !== network)
}

/** Whether the list holds the address on its own, as typed or as the server writes it back with /32 or /128. */
export function containsAddress(networks: string[], address: string): boolean {
  return [address, `${address}/32`, `${address}/128`].some((form) => networks.includes(form))
}
