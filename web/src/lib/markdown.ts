/**
 * The Markdown of the editor's preview, read into a few kinds of blocks and spans that the preview draws with Svelte's own
 * elements (ADR 0044). Nothing is ever handed to the browser as HTML: a tag in the text stays text, and a link keeps only
 * an address that opens a web page or an e-mail.
 */

/** A piece of a line. */
export type Inline =
  | { kind: 'text'; text: string }
  | { kind: 'strong'; text: string }
  | { kind: 'em'; text: string }
  | { kind: 'code'; text: string }
  | { kind: 'link'; text: string; href: string }

/** A block of the page. */
export type Block =
  | { kind: 'heading'; level: number; content: Inline[] }
  | { kind: 'paragraph'; content: Inline[] }
  | { kind: 'list'; ordered: boolean; items: Inline[][] }
  | { kind: 'quote'; content: Inline[] }
  | { kind: 'code'; text: string }
  | { kind: 'rule' }

// Each marker is followed by one blank and the rest of the line, trimmed afterwards, so that no two parts of a pattern can
// match the same blanks and backtrack over a long line.
const headingPattern = /^ {0,3}(#{1,6})\s(.*)$/
const rulePattern = /^ {0,3}([-*_])(?: *\1){2,} *$/
const quotePattern = /^ {0,3}> ?(.*)$/
const bulletPattern = /^ {0,3}[-*+]\s(.*)$/
const numberPattern = /^ {0,3}\d{1,9}[.)]\s(.*)$/
const fencePattern = /^ {0,3}(`{3,}|~{3,})/
const escapablePattern = /[\\`*_[\]()#>!-]/
const wordCharacterPattern = /[\p{L}\p{N}]/u
const blockStarts = [headingPattern, rulePattern, quotePattern, bulletPattern, numberPattern, fencePattern]

/** A heading may end with a run of `#` after a blank, which is not part of its text. */
function withoutClosingHashes(text: string): string {
  let end = text.length
  while (end > 0 && text[end - 1] === '#') end--
  if (end === text.length || (end > 0 && !/\s/.test(text[end - 1]))) return text
  return text.slice(0, end).trimEnd()
}

/** Longest address of a link, in characters. A longer one is shown as text. A format limit, not a setting. */
export const maximumLinkLength = 2000

/** The schemes a link of the preview may use. Anything else, such as javascript: or data:, is shown as text. */
const safeSchemes = new Set(['http:', 'https:', 'mailto:'])

/** Reads a whole Markdown text into blocks. */
export function parseMarkdown(source: string): Block[] {
  return new BlockReader(source.replaceAll('\r\n', '\n').split('\n')).read()
}

/** Reads one line into spans: code, strong and soft emphasis, links. Unclosed marks stay as they are. */
export function parseInline(text: string): Inline[] {
  const scanner = new InlineScanner(text)
  const parts: Inline[] = []
  let plain = ''
  let index = 0
  while (index < text.length) {
    // A backslash keeps the next mark as plain text, as Markdown writers expect.
    if (text[index] === '\\' && index + 1 < text.length && escapablePattern.test(text[index + 1])) {
      plain += text[index + 1]
      index += 2
      continue
    }

    const span = spanAt(scanner, index)
    if (span === null) {
      plain += text[index]
      index++
    } else if (span.inline.kind === 'text') {
      plain += span.inline.text
      index = span.end
    } else {
      if (plain !== '') {
        parts.push({ kind: 'text', text: plain })
      }

      plain = ''
      parts.push(span.inline)
      index = span.end
    }
  }

  if (plain !== '') {
    parts.push({ kind: 'text', text: plain })
  }

  return parts
}

/** The address when it opens a web page or an e-mail, and null otherwise. */
export function safeHref(href: string): string | null {
  const trimmed = href.trim()

  // A relative address has no scheme and would open a page of Tidhold itself, which a document has no reason to link.
  // Safari before version 17 has no URL.canParse.
  try {
    return safeSchemes.has(new URL(trimmed).protocol) ? trimmed : null
  } catch (error) {
    if (error instanceof TypeError) {
      return null
    }

    throw error
  }
}

const marks: readonly { mark: string; kind: 'strong' | 'em' | 'code' }[] = [
  { mark: '`', kind: 'code' },
  { mark: '**', kind: 'strong' },
  { mark: '__', kind: 'strong' },
  { mark: '*', kind: 'em' },
  { mark: '_', kind: 'em' },
]

function spanAt(scanner: InlineScanner, index: number): { inline: Inline; end: number } | null {
  const text = scanner.text
  if (text[index] === '[') {
    return linkAt(scanner, index)
  }

  for (const { mark, kind } of marks) {
    const end = closingMarkOf(scanner, index, mark)
    if (end >= 0) {
      return { inline: { kind, text: text.slice(index + mark.length, end) }, end: end + mark.length }
    }
  }

  return null
}

// "2 * 3" and "snake_case_name" are not emphasis: the mark must touch the text it wraps, and an underscore must not sit
// inside a word. Returns where the closing mark starts, or -1.
function closingMarkOf(scanner: InlineScanner, index: number, mark: string): number {
  const text = scanner.text
  const underscore = mark.startsWith('_')
  if (!text.startsWith(mark, index) || (underscore && isWordCharacter(text[index - 1]))) {
    return -1
  }

  const start = index + mark.length
  const end = scanner.next(mark, start)
  const wraps = end > start && text[start] !== ' ' && text[end - 1] !== ' '
  return wraps && !(underscore && isWordCharacter(text[end + mark.length])) ? end : -1
}

function linkAt(scanner: InlineScanner, index: number): { inline: Inline; end: number } | null {
  const close = scanner.closingBracketOf(index)
  const end = close < 0 ? -1 : scanner.closingParenthesisOf(close + 1)
  if (end < 0 || end - close - 2 > maximumLinkLength) {
    return null
  }

  const text = scanner.text
  const label = text.slice(index + 1, close)
  const href = safeHref(text.slice(close + 2, end))
  return { inline: href === null ? { kind: 'text', text: label } : { kind: 'link', text: label, href }, end: end + 1 }
}

/**
 * Searches one line for marks and parentheses in linear time. A line of a mebibyte of "[" or "**" would otherwise search
 * the rest of the line again at each mark, which takes minutes for text the editor accepts.
 */
class InlineScanner {
  readonly text: string
  readonly #next = new Map<string, number>()
  #closing: Int32Array | null = null
  #brackets: Int32Array | null = null

  constructor(text: string) {
    this.text = text
  }

  /**
   * Where the needle comes next, at or after the position. The reading moves forward only, so the place found last stays
   * the answer until the reading passes it, and a needle that is not found is never searched again.
   */
  next(needle: string, from: number): number {
    const known = this.#next.get(needle)
    if (known !== undefined && (known < 0 || known >= from)) {
      return known
    }

    const found = this.text.indexOf(needle, from)
    this.#next.set(needle, found)
    return found
  }

  /** The bracket that closes the one at the position, or -1: the text of a link ends there, not at a later link of the line. */
  closingBracketOf(open: number): number {
    this.#brackets ??= matchPairs(this.text, '[', ']')
    return this.#brackets[open]
  }

  /**
   * The parenthesis that closes the one at the position, or -1. The address may hold parentheses of its own, as in
   * javascript:alert(1), so the link ends at the one that balances them. All pairs are matched in one pass.
   */
  closingParenthesisOf(open: number): number {
    this.#closing ??= matchPairs(this.text, '(', ')')
    return this.text[open] === '(' ? this.#closing[open] : -1
  }
}

function matchPairs(text: string, opening: string, end: string): Int32Array {
  const closing = new Int32Array(text.length).fill(-1)
  const opened: number[] = []
  for (let index = 0; index < text.length; index++) {
    if (text[index] === opening) {
      opened.push(index)
    } else if (text[index] === end) {
      const match = opened.pop()
      if (match !== undefined) {
        closing[match] = index
      }
    }
  }

  return closing
}

function isWordCharacter(character: string | undefined): boolean {
  return character !== undefined && wordCharacterPattern.test(character)
}

/** Walks the lines once, each line starting the block its first characters announce. */
class BlockReader {
  readonly #lines: readonly string[]
  readonly #blocks: Block[] = []
  #index = 0

  constructor(lines: readonly string[]) {
    this.#lines = lines
  }

  read(): Block[] {
    while (this.#index < this.#lines.length) {
      const line = this.#lines[this.#index]
      if (line.trim() === '') {
        this.#index++
      } else if (fencePattern.test(line)) {
        this.#readFence(line)
      } else {
        this.#readLine(line)
      }
    }

    return this.#blocks
  }

  #readLine(line: string) {
    const heading = headingPattern.exec(line)
    if (heading !== null) {
      this.#blocks.push({ kind: 'heading', level: heading[1].length, content: parseInline(withoutClosingHashes(heading[2].trim())) })
      this.#index++
    } else if (rulePattern.test(line)) {
      this.#blocks.push({ kind: 'rule' })
      this.#index++
    } else if (quotePattern.test(line)) {
      this.#blocks.push({ kind: 'quote', content: parseInline(this.#take(quotePattern).join(' ')) })
    } else if (bulletPattern.test(line)) {
      this.#blocks.push({ kind: 'list', ordered: false, items: this.#take(bulletPattern).map((item) => parseInline(item.trimStart())) })
    } else if (numberPattern.test(line)) {
      this.#blocks.push({ kind: 'list', ordered: true, items: this.#take(numberPattern).map((item) => parseInline(item.trimStart())) })
    } else {
      this.#readParagraph()
    }
  }

  #readFence(opening: string) {
    const fence = (fencePattern.exec(opening)?.[1] ?? '```').charAt(0).repeat(3)
    const body: string[] = []
    this.#index++
    while (this.#index < this.#lines.length && !this.#lines[this.#index].trimStart().startsWith(fence)) {
      body.push(this.#lines[this.#index])
      this.#index++
    }

    this.#index++
    this.#blocks.push({ kind: 'code', text: body.join('\n') })
  }

  #readParagraph() {
    const text: string[] = []
    while (this.#index < this.#lines.length && this.#continuesParagraph(this.#lines[this.#index])) {
      text.push(this.#lines[this.#index].trim())
      this.#index++
    }

    this.#blocks.push({ kind: 'paragraph', content: parseInline(text.join(' ')) })
  }

  #continuesParagraph(line: string): boolean {
    return line.trim() !== '' && !blockStarts.some((pattern) => pattern.test(line))
  }

  // The lines that follow one another with the same start, without it.
  #take(pattern: RegExp): string[] {
    const taken: string[] = []
    let match = this.#index < this.#lines.length ? pattern.exec(this.#lines[this.#index]) : null
    while (match !== null) {
      taken.push(match[1].trim())
      this.#index++
      match = this.#index < this.#lines.length ? pattern.exec(this.#lines[this.#index]) : null
    }

    return taken
  }
}
