/** What decides where a document opens. */
export interface DocumentEnvironment {
  /** Whether Tidhold runs as an installed app, in its own window. */
  readonly standalone: boolean
  /** Whether the browser has a PDF viewer of its own. */
  readonly pdfViewer: boolean
  /** Whether the main pointer is a finger. */
  readonly touch: boolean
}

/**
 * Whether a document opens in Tidhold's own viewer (ADR 0058). An installed app opens a new window outside of itself, which
 * does not carry the session, and phone browsers often have no PDF viewer. On a computer the browser's own viewer stays
 * the better one: it searches, prints and selects text.
 */
export function opensInTidhold(environment: DocumentEnvironment): boolean {
  return environment.standalone || environment.touch || !environment.pdfViewer
}

export function currentDocumentEnvironment(): DocumentEnvironment {
  return {
    standalone: window.matchMedia('(display-mode: standalone)').matches || ('standalone' in navigator && navigator.standalone === true),
    pdfViewer: navigator.pdfViewerEnabled,
    touch: window.matchMedia('(pointer: coarse)').matches,
  }
}

/**
 * The text that explains why a document, or some pages of an open one, are not shown. PDF.js gives the server's status on
 * the error it throws. Any other error gets the text of <c>otherwise</c>.
 */
export function documentErrorKey(error: unknown, otherwise = 'document.unreadable'): string {
  const status = typeof error === 'object' && error !== null && 'status' in error ? error.status : undefined
  const known: Record<number, string> = {
    401: 'document.signed-out',
    404: 'document.missing',
    415: 'document.unsupported',
    422: 'document.failed',
    429: 'document.busy',
    503: 'document.busy',
  }
  return (typeof status === 'number' ? known[status] : undefined) ?? otherwise
}

// Phones refuse a canvas above about 16 million pixels, and each pixel costs 4 bytes: half of it stays sharp enough.
const maximumCanvasPixels = 8_000_000

/** Canvas pixels per CSS pixel: the screen's own density, lowered when the page would need too large a canvas. */
export function canvasDensity(width: number, height: number, deviceDensity: number): number {
  return Math.min(deviceDensity, Math.sqrt(maximumCanvasPixels / (width * height)))
}

/** The widths a document is shown at, relative to the screen. */
export const zoomLevels = [1, 1.5, 2, 3] as const

export function stepZoom(zoom: number, delta: -1 | 1): number {
  const index = zoomLevels.findIndex((level) => level === zoom)
  return zoomLevels[Math.min(zoomLevels.length - 1, Math.max(0, index + delta))]
}
