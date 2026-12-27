import { describe, expect, it } from 'vitest'
import { maximumLinkLength, parseInline, parseMarkdown, safeHref } from './markdown'

describe('parseMarkdown', () => {
  it('parseMarkdown_WhenTheTextHasHeadingsParagraphsAndRules_ReturnsTheirBlocks', () => {
    const blocks = parseMarkdown('# Title\n\nFirst line\nsame paragraph\n\n---\n### Small')

    expect(blocks).toEqual([
      { kind: 'heading', level: 1, content: [{ kind: 'text', text: 'Title' }] },
      { kind: 'paragraph', content: [{ kind: 'text', text: 'First line same paragraph' }] },
      { kind: 'rule' },
      { kind: 'heading', level: 3, content: [{ kind: 'text', text: 'Small' }] },
    ])
  })

  it('parseMarkdown_WhenHeadingsEndWithHashesOrHaveExtraBlanks_KeepsOnlyTheirText', () => {
    const blocks = parseMarkdown('##   Notes ##  \n# C#\n-    spaced item')

    expect(blocks).toEqual([
      { kind: 'heading', level: 2, content: [{ kind: 'text', text: 'Notes' }] },
      { kind: 'heading', level: 1, content: [{ kind: 'text', text: 'C#' }] },
      { kind: 'list', ordered: false, items: [[{ kind: 'text', text: 'spaced item' }]] },
    ])
  })

  it('parseMarkdown_WhenTheTextHasLists_GroupsTheirItems', () => {
    const blocks = parseMarkdown('- one\n- two\n\n1. first\n2) second')

    expect(blocks).toEqual([
      { kind: 'list', ordered: false, items: [[{ kind: 'text', text: 'one' }], [{ kind: 'text', text: 'two' }]] },
      { kind: 'list', ordered: true, items: [[{ kind: 'text', text: 'first' }], [{ kind: 'text', text: 'second' }]] },
    ])
  })

  it('parseMarkdown_WhenAFencedBlockHoldsMarkup_KeepsItAsText', () => {
    const blocks = parseMarkdown('```\n<script>alert(1)</script>\n# not a title\n```\nafter')

    expect(blocks).toEqual([
      { kind: 'code', text: '<script>alert(1)</script>\n# not a title' },
      { kind: 'paragraph', content: [{ kind: 'text', text: 'after' }] },
    ])
  })

  it('parseMarkdown_WhenAFenceIsNeverClosed_KeepsTheRestAsCode', () => {
    expect(parseMarkdown('~~~\ncode')).toEqual([{ kind: 'code', text: 'code' }])
  })

  it('parseMarkdown_WhenLinesStartWithAQuoteMark_MakesOneQuote', () => {
    expect(parseMarkdown('> said\n> twice')).toEqual([{ kind: 'quote', content: [{ kind: 'text', text: 'said twice' }] }])
  })

  it('parseMarkdown_WhenTheTextHoldsHtml_KeepsItAsText', () => {
    expect(parseMarkdown('<img src=x onerror=alert(1)>')).toEqual([{ kind: 'paragraph', content: [{ kind: 'text', text: '<img src=x onerror=alert(1)>' }] }])
  })

  it('parseMarkdown_WhenLinesEndWithCarriageReturns_ReadsThemAsLines', () => {
    expect(parseMarkdown('# A\r\nb')).toEqual([
      { kind: 'heading', level: 1, content: [{ kind: 'text', text: 'A' }] },
      { kind: 'paragraph', content: [{ kind: 'text', text: 'b' }] },
    ])
  })
})

describe('parseInline', () => {
  it('parseInline_WhenTheLineHasEmphasisAndCode_SplitsIt', () => {
    expect(parseInline('a **bold** and *soft* or `x*y`')).toEqual([
      { kind: 'text', text: 'a ' },
      { kind: 'strong', text: 'bold' },
      { kind: 'text', text: ' and ' },
      { kind: 'em', text: 'soft' },
      { kind: 'text', text: ' or ' },
      { kind: 'code', text: 'x*y' },
    ])
  })

  it('parseInline_WhenALinkIsSafe_KeepsItsAddress', () => {
    expect(parseInline('see [the site](https://example.org/a)')).toEqual([
      { kind: 'text', text: 'see ' },
      { kind: 'link', text: 'the site', href: 'https://example.org/a' },
    ])
  })

  it('parseInline_WhenABracketComesBeforeALink_KeepsItOutOfTheLink', () => {
    expect(parseInline('[ ] task [doc](https://example.org)')).toEqual([
      { kind: 'text', text: '[ ] task ' },
      { kind: 'link', text: 'doc', href: 'https://example.org' },
    ])
  })

  it('safeHref_WhenTheBrowserHasNoCanParse_StillReadsTheAddress', () => {
    const canParse = URL.canParse
    Reflect.deleteProperty(URL, 'canParse')
    try {
      expect(safeHref('https://example.org')).toBe('https://example.org')
      expect(safeHref('not an address')).toBeNull()
    } finally {
      URL.canParse = canParse
    }
  })

  it('parseInline_WhenALinkRunsScript_KeepsOnlyItsText', () => {
    expect(parseInline('[click](javascript:alert(1))')).toEqual([{ kind: 'text', text: 'click' }])
  })

  it('parseInline_WhenAMarkIsEscapedOrUnclosed_KeepsItAsText', () => {
    expect(parseInline('\\*not\\* and 2 * 3 and snake_case_name')).toEqual([{ kind: 'text', text: '*not* and 2 * 3 and snake_case_name' }])
  })
})

describe('parseMarkdown on hostile text', () => {
  it.each([
    ['brackets', '['],
    ['empty links never closed', '[]('],
    ['strong marks never closed', '**a'],
    ['code marks', '`'],
  ])('parseMarkdown_WhenAMebibyteOf%sIsGiven_ReadsItInUnderASecond', (_, unit) => {
    const source = unit.repeat(Math.ceil(1_048_576 / unit.length))
    const started = performance.now()

    parseMarkdown(source)

    expect(performance.now() - started).toBeLessThan(1000)
  })

  it('parseInline_WhenTheAddressOfALinkIsLongerThanTheLimit_KeepsItAsText', () => {
    const address = `https://example.org/${'a'.repeat(maximumLinkLength)}`

    expect(parseInline(`[far](${address})`)).toEqual([{ kind: 'text', text: `[far](${address})` }])
  })
})

describe('safeHref', () => {
  it.each([
    ['https://example.org', 'https://example.org'],
    ['http://example.org/a?b=c', 'http://example.org/a?b=c'],
    ['mailto:ana@example.org', 'mailto:ana@example.org'],
    ['javascript:alert(1)', null],
    ['JaVaScRiPt:alert(1)', null],
    ['data:text/html,<b>x</b>', null],
    ['/api/files/content?path=a', null],
    ['vbscript:x', null],
  ])('safeHref_WhenTheAddressIs%s_Returns%s', (href, expected) => {
    expect(safeHref(href)).toBe(expected)
  })
})
