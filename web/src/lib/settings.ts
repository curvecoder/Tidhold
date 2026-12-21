import type { SettingView } from './contracts'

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

/** Keeps the settings whose key or value contains the words typed. */
export function filterSettings(settings: SettingView[], query: string): SettingView[] {
  const words = query.trim().toLowerCase().split(/\s+/).filter(Boolean)
  return words.length === 0
    ? settings
    : settings.filter((setting) => words.every((word) => `${setting.key} ${setting.value ?? ''}`.toLowerCase().includes(word)))
}
