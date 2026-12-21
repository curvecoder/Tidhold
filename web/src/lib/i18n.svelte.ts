/** Text of the interface in one language, by key. */
export type Messages = Record<string, string>

const fallback = 'en'

// Every file in the locales folder is a language: adding one is adding its file (ADR 0025).
const files = import.meta.glob<Messages>('../locales/*.json', { eager: true, import: 'default' })

export const translations: Record<string, Messages> = Object.fromEntries(
  Object.entries(files).map(([path, messages]) => [path.replace(/^.*\/([^/]+)\.json$/, '$1'), messages]),
)

/** Languages the interface can be shown in, each named in its own language. */
export const languages: { tag: string; name: string }[] = Object.entries(translations)
  .map(([tag, messages]) => ({ tag, name: messages['language.name'] ?? tag }))
  .sort((a, b) => a.name.localeCompare(b.name))

let current = $state(fallback)

/** Language the interface is shown in. */
export function currentLanguage(): string {
  return current
}

/** Shows the interface in this language, or in English when there is no file for it. */
export function useLanguage(tag: string): void {
  current = tag in translations ? tag : fallback
  if (typeof document !== 'undefined') {
    document.documentElement.lang = current
  }
}

/**
 * The language to show: the one the user chose, else the first of the browser's languages there is a file for (the
 * exact tag, then its base language), else English.
 */
export function pickLanguage(chosen: string | null | undefined, browser: readonly string[], available: readonly string[]): string {
  const candidates = [chosen, ...browser].filter((tag): tag is string => typeof tag === 'string' && tag !== '')
  for (const tag of candidates) {
    const exact = available.find((name) => name.toLowerCase() === tag.toLowerCase())
    const base = available.find((name) => name.toLowerCase() === tag.split('-')[0].toLowerCase())
    const found = exact ?? base
    if (found !== undefined) {
      return found
    }
  }

  return fallback
}

/** Puts the named values in a text: <c>{name}</c> becomes the value of name. */
export function format(text: string, values: Record<string, string | number>): string {
  return text.replace(/\{(\w+)\}/g, (whole, name: string) => (name in values ? String(values[name]) : whole))
}

/** The text of a key in the current language, with its values filled. English, then the key, when it is missing. */
export function t(key: string, values: Record<string, string | number> = {}): string {
  return format(translations[current]?.[key] ?? translations[fallback]?.[key] ?? key, values)
}

/**
 * The text for a count, singular or plural as the language counts (French says "0 fichier", English "0 files"): the
 * key ends in <c>.one</c> or <c>.other</c>, and <c>{count}</c> is filled.
 */
export function tn(key: string, count: number, values: Record<string, string | number> = {}): string {
  const category = new Intl.PluralRules(current).select(count) === 'one' ? 'one' : 'other'
  return t(`${key}.${category}`, { count: new Intl.NumberFormat(current).format(count), ...values })
}
