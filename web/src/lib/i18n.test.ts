import { describe, expect, it } from 'vitest'
import { format, languages, pickLanguage, tn, translations, useLanguage } from './i18n.svelte'

const english = translations.en
const placeholders = (text: string) => [...text.matchAll(/\{(\w+)\}/g)].map((match) => match[1]).sort()

// The interface sources as text, read by Vite like the translation files themselves.
const sources = import.meta.glob<string>(['../**/*.svelte', '../**/*.ts', '!../**/*.test.ts'], { eager: true, query: '?raw', import: 'default' })

describe('translations', () => {
  it.each(languages.map((language) => language.tag))('%s has every English key, none empty, with the same placeholders', (tag) => {
    const other = translations[tag]

    expect(Object.keys(other).sort()).toEqual(Object.keys(english).sort())
    for (const [key, text] of Object.entries(english)) {
      expect(other[key], key).not.toBe('')
      expect(placeholders(other[key]), key).toEqual(placeholders(text))
    }
  })

  it('has every key the interface asks for', () => {
    const used = Object.values(sources).flatMap((text) => [...text.matchAll(/\bt\(\s*'([\w.-]+)'/g)].map((match) => match[1]))

    expect(used.length).toBeGreaterThan(0)
    expect(used.filter((key) => !(key in english))).toEqual([])
  })

  it('has the singular and plural of every count the interface asks for', () => {
    const counted = Object.values(sources).flatMap((text) => [...text.matchAll(/\btn\(\s*'([\w.-]+)'/g)].map((match) => match[1]))

    expect(counted.flatMap((key) => [`${key}.one`, `${key}.other`]).filter((key) => !(key in english))).toEqual([])
  })

  it('names each language in that language', () => {
    expect(languages.find((language) => language.tag === 'fr')?.name).toBe('Français')
    expect(languages.find((language) => language.tag === 'en')?.name).toBe('English')
  })
})

describe('pickLanguage', () => {
  const available = ['en', 'fr', 'pt-BR']

  it('keeps the language the user chose', () => {
    expect(pickLanguage('fr', ['en-US'], available)).toBe('fr')
  })

  it('follows the browser when the user chose nothing', () => {
    expect(pickLanguage(null, ['de-DE', 'fr-CA', 'en'], available)).toBe('fr')
  })

  it('takes the exact region before the base language', () => {
    expect(pickLanguage(null, ['pt-BR'], available)).toBe('pt-BR')
  })

  it('falls back to English when nothing matches', () => {
    expect(pickLanguage('de', ['ja-JP'], available)).toBe('en')
  })
})

describe('format', () => {
  it('fills the named values', () => {
    expect(format('{sent} of {total} files', { sent: 3, total: 10 })).toBe('3 of 10 files')
  })

  it('leaves an unknown name as written', () => {
    expect(format('{missing} left', {})).toBe('{missing} left')
  })
})

describe('tn', () => {
  it('follows the plural rules of the language', () => {
    translations.en['test.files.one'] = '{count} file'
    translations.en['test.files.other'] = '{count} files'
    translations.fr['test.files.one'] = '{count} fichier'
    translations.fr['test.files.other'] = '{count} fichiers'

    useLanguage('en')
    const english = [tn('test.files', 0), tn('test.files', 1), tn('test.files', 2)]
    useLanguage('fr')
    const french = [tn('test.files', 0), tn('test.files', 1), tn('test.files', 2)]
    useLanguage('en')

    expect(english).toEqual(['0 files', '1 file', '2 files'])
    expect(french).toEqual(['0 fichier', '1 fichier', '2 fichiers'])
  })
})
