import { ApiError } from './api'
import type { FileOnlyReason, SettingView } from './contracts'

/** Settings grouped by their section, such as "RateLimiting", in key order. */
export function groupSettings(settings: SettingView[]): { section: string; settings: SettingView[] }[] {
  const groups = new Map<string, SettingView[]>()
  for (const setting of [...settings].sort((a, b) => a.key.localeCompare(b.key))) {
    const section = sectionOf(setting.key)
    groups.set(section, [...(groups.get(section) ?? []), setting])
  }

  return [...groups].map(([section, entries]) => ({ section, settings: entries }))
}

/** "Tidhold:Notifications:Ntfy:Url" → "Notifications: Ntfy". */
export function sectionOf(key: string): string {
  const parts = key.split(':').slice(1, -1)
  return parts.length === 0 ? key : parts.length === 1 ? parts[0] : `${parts[0]}: ${parts.slice(1).join(': ')}`
}

/** The last part of the key, the name shown next to the field. */
export function nameOf(key: string): string {
  return key.split(':').at(-1) ?? key
}

/** Keeps the settings whose key, value or description contains the words typed. */
export function filterSettings(settings: SettingView[], query: string, describe: (key: string) => string = () => ''): SettingView[] {
  const words = query.trim().toLowerCase().split(/\s+/).filter(Boolean)
  return words.length === 0
    ? settings
    : settings.filter((setting) => words.every((word) => `${setting.key} ${setting.value ?? ''} ${describe(setting.key)}`.toLowerCase().includes(word)))
}

/** What the field of a setting shows before anyone types in it. A secret is never sent to the browser. */
export function shownValue(setting: SettingView): string {
  return setting.isSecret ? '' : (setting.value ?? '')
}

/** The fields after a reading of the settings: those someone typed in keep their text, except the one just saved. */
export function draftsAfter(read: SettingView[], before: SettingView[], drafts: Record<string, string>, saved?: string): Record<string, string> {
  const typed = before.filter((setting) => setting.key !== saved && setting.key in drafts && drafts[setting.key] !== shownValue(setting)).map((setting) => setting.key)
  return Object.fromEntries(read.map((setting) => [setting.key, typed.includes(setting.key) ? drafts[setting.key] : shownValue(setting)]))
}

/** Key of the translation that says what a setting does. */
export function descriptionKey(key: string): string {
  return `settings.description.${key}`
}

/** Key of the translation that says why a setting stays in the settings file. */
export function fileOnlyKey(reason: FileOnlyReason | null): string {
  return reason === null ? 'settings.file-only' : `settings.file-only.${reason}`
}

/** Problem type of a sensitive change asked without a recent re-authentication. */
export const reauthenticationRequired = 'reauthentication-required'

/** True when the server refused a change until the password and second factor are typed again (ADR 0037). */
export function needsReauthentication(error: unknown): boolean {
  return error instanceof ApiError && error.status === 403 && error.problem.type === reauthenticationRequired
}
