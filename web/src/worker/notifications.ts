/*
 * What the service worker shows for a Web Push notification (ADR 0055). The payload comes from the server, encrypted for
 * this browser, but the worker still treats it as data: it shows text only and opens addresses of the app itself.
 */

export interface Notice {
  title: string
  body: string
  url: string
  tag: string
}

// Systems show a few lines at most. The limits only keep an odd payload from making a notification of a whole page.
const titleLimit = 200
const bodyLimit = 1000

const plainNotice: Notice = { title: 'Tidhold', body: '', url: '/', tag: 'tidhold' }

function textOf(value: unknown, limit: number): string | null {
  return typeof value === 'string' ? value.slice(0, limit) : null
}

export function noticeOf(text: string): Notice {
  let data: unknown
  try {
    data = JSON.parse(text)
  } catch {
    // A payload that is not JSON still shows that something happened: the person opens the app to see what.
    return plainNotice
  }

  if (typeof data !== 'object' || data === null || Array.isArray(data)) {
    return plainNotice
  }

  const fields = data as Record<string, unknown>
  const title = textOf(fields.title, titleLimit)
  if (title === null) {
    return plainNotice
  }

  return {
    title,
    body: textOf(fields.body, bodyLimit) ?? '',
    url: textOf(fields.url, bodyLimit) ?? '/',
    tag: textOf(fields.tag, titleLimit) ?? plainNotice.tag,
  }
}

/** The address a click opens: the one of the payload when it belongs to the app, the app's home otherwise. */
export function targetOf(url: string, origin: string): string {
  const home = new URL('/', origin).href
  if (!url.startsWith('/') || url.startsWith('//') || url.startsWith('/\\')) {
    return home
  }

  const target = new URL(url, origin)
  return target.origin === origin ? target.href : home
}
