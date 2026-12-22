import { currentLanguage, translations } from './i18n.svelte'
/** Paths inside a home as the API names them: names separated by "/", empty for the home itself. */

export function joinPath(folder: string, name: string): string {
  return folder === '' ? name : `${folder}/${name}`
}

export function parentOf(path: string): string {
  const slash = path.lastIndexOf('/')
  return slash < 0 ? '' : path.slice(0, slash)
}

/** Each folder of the path with the path that opens it, from the top. */
export function breadcrumbs(path: string): { name: string; path: string }[] {
  if (path === '') {
    return []
  }

  const names = path.split('/')
  return names.map((name, index) => ({ name, path: names.slice(0, index + 1).join('/') }))
}

export function contentUrl(path: string, share?: string): string {
  return `/api/files/content?path=${encodeURIComponent(path)}${spaceQuery(share, '&')}`
}

/** The whole folder as one zip archive, written by the server while it is downloaded. */
export function archiveUrl(path: string, share?: string): string {
  return `/api/files/archive?path=${encodeURIComponent(path)}${spaceQuery(share, '&')}`
}

export function listUrl(path: string, share?: string): string {
  return `/api/files/list?path=${encodeURIComponent(path)}${spaceQuery(share, '&')}`
}

const englishUnits = ['B', 'KB', 'MB', 'GB', 'TB']

/** The unit names of a language, from its file (French writes octets: o, Ko, Mo), else the English ones. */
function unitsFor(locale: string): string[] {
  const names = translations[locale]?.['size.units'] ?? translations[locale.split('-')[0]]?.['size.units']
  const units = names?.split(',').map((name) => name.trim())
  return units?.length === englishUnits.length ? units : englishUnits
}

/** A size in bytes, in binary units with one decimal, as the reader's language writes numbers. */
export function formatSize(bytes: number, locale: string = currentLanguage()): string {
  const units = unitsFor(locale)
  let value = bytes
  let unit = 0
  while (value >= 1024 && unit < units.length - 1) {
    value /= 1024
    unit++
  }

  return `${new Intl.NumberFormat(locale, { maximumFractionDigits: unit === 0 ? 0 : 1 }).format(value)} ${units[unit]}`
}

export type Access = 'owner' | 'manage' | 'write' | 'read'

/** The share part of a query: nothing for the user's home. */
export function spaceQuery(share: string | undefined, separator: '?' | '&'): string {
  return share === undefined ? '' : `${separator}share=${encodeURIComponent(share)}`
}

/** Whether the user may upload, create, rename, move and delete here. */
export function canWrite(access: Access): boolean {
  return access !== 'read'
}

/** Whether the user may change who has access to the share. */
export function canManage(access: Access): boolean {
  return access === 'owner' || access === 'manage'
}
