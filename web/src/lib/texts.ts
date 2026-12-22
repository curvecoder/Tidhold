/** What the server lets the text editor open (ADR 0044). */
export interface TextEditorCapabilities {
  /** Extensions, each starting with a dot. */
  extensions: string[]
  /** Largest file opened, in bytes. */
  maximumBytes: number
}

/** How a file wrote its text, kept so that a save changes only what the user typed. */
export interface TextFormat {
  byteOrderMark: boolean
  lineBreak: '\n' | '\r\n'
}

/** A file read as text, with the way it was written. */
export interface DecodedText extends TextFormat {
  text: string
}

const markdownExtensions = new Set(['.md', '.markdown'])
const byteOrderMark = '\uFEFF'

/** Whether the editor opens this file: a listed extension and no larger than the limit. A folder has no size. */
export function canEditText(name: string, size: number | null, capabilities: TextEditorCapabilities): boolean {
  const extension = extensionOf(name)
  return size !== null && size <= capabilities.maximumBytes && extension !== '' && capabilities.extensions.some((listed) => listed.toLowerCase() === extension)
}

/** Whether the file gets a Markdown preview. */
export function isMarkdown(name: string): boolean {
  return markdownExtensions.has(extensionOf(name))
}

/** The text of a UTF-8 file, or null for any other content, which the editor would damage on save. */
export function decodeText(bytes: ArrayBuffer): DecodedText | null {
  let text: string
  try {
    text = new TextDecoder('utf-8', { fatal: true, ignoreBOM: true }).decode(bytes)
  } catch (error) {
    // The decoder refuses bytes that are not UTF-8 with a TypeError: the file is then not text the editor can save back.
    if (error instanceof TypeError) {
      return null
    }

    throw error
  }

  // A zero byte never appears in text: the file is binary even when its bytes happen to be valid UTF-8.
  if (text.includes('\u0000')) {
    return null
  }

  const hasMark = text.startsWith(byteOrderMark)
  const body = hasMark ? text.slice(byteOrderMark.length) : text
  return { text: body, byteOrderMark: hasMark, lineBreak: body.includes('\r\n') ? '\r\n' : '\n' }
}

/** The bytes to save. A text area gives its lines with \n only: they go back to the file's own line breaks. */
export function encodeText(text: string, format: TextFormat): Uint8Array<ArrayBuffer> {
  const lines = text.replaceAll('\r\n', '\n')
  const body = format.lineBreak === '\r\n' ? lines.replaceAll('\n', '\r\n') : lines
  return new TextEncoder().encode(format.byteOrderMark ? byteOrderMark + body : body)
}

function extensionOf(name: string): string {
  const dot = name.lastIndexOf('.')
  return dot > 0 ? name.slice(dot).toLowerCase() : ''
}

/**
 * Whether the tag can protect a save: a strong tag names the exact bytes read. Without one, the editor cannot tell the
 * server which version it replaces and would overwrite a newer one (ADR 0044).
 */
export function isStrongTag(tag: string | null): tag is string {
  return tag !== null && tag.startsWith('"') && tag.endsWith('"') && tag.length > 2
}

/** The name a new text file gets, or why the typed name cannot be used. */
export type NewTextFileName = { kind: 'ok'; name: string } | { kind: 'exists'; name: string } | { kind: 'empty' } | { kind: 'not-text' }

/**
 * The name of a new text file from what the user typed. A name without extension gets the first one of the editor's list,
 * so that the administrator chooses it with the same setting. A name the folder already holds is refused before the
 * request, which still refuses to replace a file created meanwhile.
 */
export function newTextFileName(typed: string, existing: readonly string[], capabilities: TextEditorCapabilities): NewTextFileName {
  const trimmed = typed.trim()
  if (trimmed === '') {
    return { kind: 'empty' }
  }

  const extension = extensionOf(trimmed)
  const opened = capabilities.extensions.map((listed) => listed.toLowerCase())
  if (opened.length === 0 || (extension !== '' && !opened.includes(extension))) {
    return { kind: 'not-text' }
  }

  const name = extension === '' ? trimmed + capabilities.extensions[0] : trimmed
  return existing.includes(name) ? { kind: 'exists', name } : { kind: 'ok', name }
}
