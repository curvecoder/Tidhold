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

export function contentUrl(path: string): string {
  return `/api/files/content?path=${encodeURIComponent(path)}`
}

export function listUrl(path: string): string {
  return `/api/files/list?path=${encodeURIComponent(path)}`
}

const units = ['B', 'KB', 'MB', 'GB', 'TB']

/** A size in bytes, in binary units with one decimal, as the reader's language writes numbers. */
export function formatSize(bytes: number, locale?: string): string {
  let value = bytes
  let unit = 0
  while (value >= 1024 && unit < units.length - 1) {
    value /= 1024
    unit++
  }

  return `${new Intl.NumberFormat(locale, { maximumFractionDigits: unit === 0 ? 0 : 1 }).format(value)} ${units[unit]}`
}
