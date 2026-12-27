/**
 * Tidhold's own icons (T41): filled shapes on a 24-unit grid, drawn here so the page loads no icon font or remote file
 * under its strict content policy. Each shape names its part. The Icon component paints a part with the icon's hue,
 * with a lighter copy of it, or with the detail colour that stands out on the hue in both themes.
 */
export type IconPart = 'fill' | 'soft' | 'detail' | 'detail-soft' | 'detail-line' | 'line'

export interface IconShape {
  part: IconPart
  d: string
  /** Width of a line part, in grid units. */
  width?: number
}

/** The hues of app.css. Inherit takes the colour of the text around the icon. */
export type Tone =
  | 'yellow'
  | 'pink'
  | 'teal'
  | 'violet'
  | 'red'
  | 'blue'
  | 'green'
  | 'orange'
  | 'brown'
  | 'indigo'
  | 'slate'
  | 'neutral'
  | 'accent'
  | 'inherit'

/** A circle as a path, so every shape of an icon is one path element. */
export function circlePath(cx: number, cy: number, r: number): string {
  return `M${cx - r} ${cy}a${r} ${r} 0 1 0 ${2 * r} 0a${r} ${r} 0 1 0 ${-2 * r} 0z`
}

/** A rectangle with round corners as a path. The radius is at most half of the shorter side, as SVG's own rect does. */
export function roundedRectPath(x: number, y: number, width: number, height: number, radius: number): string {
  const r = Math.min(radius, width / 2, height / 2)
  if (r === 0) {
    return `M${x} ${y}h${width}v${height}h${-width}z`
  }

  const arc = (dx: number, dy: number) => `a${r} ${r} 0 0 1 ${dx} ${dy}`
  return (
    `M${x + r} ${y}h${width - 2 * r}${arc(r, r)}v${height - 2 * r}${arc(-r, r)}` +
    `h${-(width - 2 * r)}${arc(-r, -r)}v${-(height - 2 * r)}${arc(r, -r)}z`
  )
}

const page: IconShape[] = [
  { part: 'fill', d: 'M6 3h8l5 5v12a1 1 0 0 1-1 1H6a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1z' },
  { part: 'detail-soft', d: 'M14 3v5h5z' },
]

const folder: IconShape[] = [
  { part: 'fill', d: 'M3 6.5A1.5 1.5 0 0 1 4.5 5h4.6l2 2h8.4A1.5 1.5 0 0 1 21 8.5v9a1.5 1.5 0 0 1-1.5 1.5h-15A1.5 1.5 0 0 1 3 17.5z' },
  { part: 'detail-soft', d: 'M3 9h18v8.5a1.5 1.5 0 0 1-1.5 1.5h-15A1.5 1.5 0 0 1 3 17.5z' },
]

export const iconShapes = {
  // The mark of Tidhold: its folder with the initial. The favicon and the icons of the applications are drawn from it.
  logo: [folder[0], { part: 'detail', d: 'M7.8 10h8.4v2.1h-3.1v5.1h-2.2v-5.1H7.8z' }],
  folder,
  file: page,
  document: [...page, { part: 'detail-line', d: 'M8 13h8M8 16h6' }],
  text: [...page, { part: 'detail-line', d: 'M8 11h8M8 14h8M8 17h5' }],
  pdf: [...page, { part: 'detail', d: roundedRectPath(7.5, 12, 9, 5, 1) }],
  sheet: [...page, { part: 'detail-line', d: 'M8 11h8v6H8zM12 11v6M8 14h8', width: 1.4 }],
  code: [...page, { part: 'detail-line', d: 'M10.5 11.5 8.5 14l2 2.5M13.5 11.5l2 2.5-2 2.5' }],
  archive: [
    ...page,
    { part: 'detail', d: `${roundedRectPath(9, 5, 2, 2, 0)}${roundedRectPath(9, 9, 2, 2, 0)}${roundedRectPath(8.5, 13, 3, 4.5, 1)}` },
  ],
  slides: [
    { part: 'fill', d: roundedRectPath(3, 4, 18, 13, 2) },
    { part: 'line', d: 'M12 17v3M8.5 20.5h7', width: 1.8 },
    { part: 'detail-line', d: 'M8 13v-2.5M12 13V8M16 13v-3.5', width: 1.8 },
  ],
  image: [
    { part: 'fill', d: roundedRectPath(3, 4, 18, 16, 2) },
    { part: 'detail', d: circlePath(9, 9.5, 1.8) },
    { part: 'detail-line', d: 'M4 18l5-5 4 4 3-3 4 4' },
  ],
  video: [
    { part: 'fill', d: roundedRectPath(3, 5, 18, 14, 2.5) },
    { part: 'detail', d: 'M10 9.2v5.6l4.8-2.8z' },
  ],
  audio: [
    { part: 'fill', d: roundedRectPath(3, 3, 18, 18, 4) },
    { part: 'detail-line', d: 'M10 16.5V8l7-1.5V15', width: 1.7 },
    { part: 'detail', d: `${circlePath(8.5, 16.5, 1.8)}${circlePath(15.5, 15, 1.8)}` },
  ],
  photos: [
    { part: 'soft', d: roundedRectPath(6, 3, 15, 13, 2) },
    { part: 'fill', d: roundedRectPath(3, 7, 15, 13, 2) },
    { part: 'detail', d: circlePath(8, 11.5, 1.5) },
    { part: 'detail-line', d: 'M4 18.5l4-4 3 3 2.5-2.5 3.5 3.5' },
  ],
  'folder-plus': [...folder, { part: 'detail-line', d: 'M12 10.5v6M9 13.5h6', width: 1.8 }],
  'folder-up': [...folder, { part: 'detail-line', d: 'M12 16.5v-6M9.2 13.2l2.8-2.8 2.8 2.8', width: 1.8 }],
  upload: [
    { part: 'fill', d: 'M4 14h4l1.5 2h5l1.5-2h4v4.5a1.5 1.5 0 0 1-1.5 1.5h-13A1.5 1.5 0 0 1 4 18.5z' },
    { part: 'line', d: 'M12 13V4M8 8l4-4 4 4' },
  ],
  shared: [
    { part: 'fill', d: `${circlePath(9, 8, 3.2)}M3 19c0-3.3 2.7-5.5 6-5.5s6 2.2 6 5.5z` },
    { part: 'soft', d: `${circlePath(17, 9, 2.5)}M15.5 13.8c3 .2 5.5 2 5.5 5.2h-4z` },
  ],
  // Two links of a chain, each a capsule along the diagonal, overlapping at their ends.
  link: [
    { part: 'line', d: 'M7.76 20.76L13.26 15.26A3.2 3.2 0 0 0 8.74 10.74L3.24 16.24A3.2 3.2 0 0 0 7.76 20.76z' },
    { part: 'line', d: 'M15.26 13.26L20.76 7.76A3.2 3.2 0 0 0 16.24 3.24L10.74 8.74A3.2 3.2 0 0 0 15.26 13.26z' },
  ],
  trash: [
    { part: 'fill', d: 'M6.5 8h11l-1 11.5a1.5 1.5 0 0 1-1.5 1.5h-6a1.5 1.5 0 0 1-1.5-1.5z' },
    { part: 'line', d: 'M4 5.5h16M9.5 5.5V3.5h5v2', width: 1.8 },
    { part: 'detail-line', d: 'M10 11v6M14 11v6', width: 1.4 },
  ],
  chat: [
    { part: 'fill', d: 'M5.5 4h13A1.5 1.5 0 0 1 20 5.5v9a1.5 1.5 0 0 1-1.5 1.5H9l-5 4V5.5A1.5 1.5 0 0 1 5.5 4z' },
    { part: 'detail-line', d: 'M8 8.5h8M8 11.5h5' },
  ],
  activity: [{ part: 'fill', d: 'M6 16v-5a6 6 0 0 1 12 0v5l1.5 2h-15zM10 19.5h4a2 2 0 0 1-4 0z' }],
  calendar: [
    { part: 'fill', d: roundedRectPath(3, 5, 18, 16, 2.5) },
    { part: 'detail-line', d: 'M3 10h18' },
    { part: 'line', d: 'M8 3v4M16 3v4' },
    { part: 'detail', d: roundedRectPath(7, 13, 3, 3, 0.6) },
  ],
  contact: [
    { part: 'fill', d: roundedRectPath(4, 3, 16, 18, 2.5) },
    { part: 'detail', d: `${circlePath(12, 10, 2.8)}M7.5 17.5c.6-2.3 2.4-3.4 4.5-3.4s3.9 1.1 4.5 3.4z` },
  ],
  administration: [
    { part: 'fill', d: 'M12 3l7 3v5.5c0 4.5-3 8-7 9.5-4-1.5-7-5-7-9.5V6z' },
    { part: 'detail-line', d: 'M9 12l2 2 4-4', width: 1.8 },
  ],
  account: [
    { part: 'fill', d: circlePath(12, 12, 9) },
    { part: 'detail', d: `${circlePath(12, 10, 3)}M6.6 17.6c1.2-1.9 3.1-3 5.4-3s4.2 1.1 5.4 3a7 7 0 0 1-10.8 0z` },
  ],
  'sign-out': [{ part: 'line', d: 'M14 4h4a1 1 0 0 1 1 1v14a1 1 0 0 1-1 1h-4M10 8l-4 4 4 4M6 12h10' }],
  search: [{ part: 'line', d: `${circlePath(11, 11, 6)}M20 20l-4.5-4.5` }],
  plus: [{ part: 'line', d: 'M12 5v14M5 12h14', width: 2.2 }],
  'chevron-down': [{ part: 'line', d: 'M7 10l5 5 5-5' }],
  menu: [{ part: 'line', d: 'M4 7h16M4 12h16M4 17h16' }],
  close: [{ part: 'line', d: 'M6 6l12 12M18 6 6 18' }],
} satisfies Record<string, IconShape[]>

export type IconName = keyof typeof iconShapes

/** The hue each icon takes unless a screen gives another: one per file kind and one per section of the side bar. */
export const defaultTones: Record<IconName, Tone> = {
  logo: 'accent',
  folder: 'yellow',
  file: 'neutral',
  document: 'blue',
  text: 'slate',
  pdf: 'red',
  sheet: 'green',
  code: 'indigo',
  archive: 'brown',
  slides: 'orange',
  image: 'pink',
  video: 'teal',
  audio: 'violet',
  photos: 'pink',
  'folder-plus': 'yellow',
  'folder-up': 'yellow',
  upload: 'blue',
  shared: 'green',
  link: 'teal',
  trash: 'neutral',
  chat: 'green',
  activity: 'orange',
  calendar: 'red',
  contact: 'orange',
  administration: 'indigo',
  account: 'accent',
  'sign-out': 'neutral',
  search: 'inherit',
  plus: 'inherit',
  'chevron-down': 'inherit',
  menu: 'inherit',
  close: 'inherit',
}
