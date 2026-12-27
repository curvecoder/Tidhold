import { circlePath, iconShapes, roundedRectPath, type IconShape } from './icons'
import { extensions } from './kinds'

/** Lucide's drawings (ISC licence) of the actions the desktop application offers, with the names Lucide gives them. */
const actions: Record<string, string> = {
  'refresh-cw': 'M3 12a9 9 0 0 1 9-9 9.75 9.75 0 0 1 6.74 2.74L21 8M21 3v5h-5M21 12a9 9 0 0 1-9 9 9.75 9.75 0 0 1-6.74-2.74L3 16M8 16H3v5',
  pause: roundedRectPath(14, 3, 5, 18, 1) + roundedRectPath(5, 3, 5, 18, 1),
  play: 'M5 5a2 2 0 0 1 3.008-1.728l11.997 6.998a2 2 0 0 1 .003 3.458l-12 7A2 2 0 0 1 5 19z',
  'folder-open':
    'M6 14l1.5-2.9A2 2 0 0 1 9.24 10H20a2 2 0 0 1 1.94 2.5l-1.54 6a2 2 0 0 1-1.95 1.5H4a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h3.9a2 2 0 0 1 1.69.9l.81 1.2a2 2 0 0 0 1.67.9H18a2 2 0 0 1 2 2v2',
  'arrow-up': 'M5 12l7-7 7 7M12 19V5',
  'arrow-down': 'M12 5v14M19 12l-7 7-7-7',
  check: 'M20 6 9 17l-5-5',
  ellipsis: circlePath(12, 12, 1) + circlePath(19, 12, 1) + circlePath(5, 12, 1),
}

/** Icons of the desktop application alone, drawn like the others. */
const own: Record<string, IconShape[]> = {
  settings: [
    { part: 'fill', d: roundedRectPath(3, 3, 18, 18, 4) },
    { part: 'detail-line', d: 'M7 9h10M7 15h10', width: 1.6 },
    { part: 'detail', d: circlePath(14.5, 9, 2) + circlePath(9.5, 15, 2) },
  ],
}

/**
 * What the desktop application (src/Tidhold.Sync.Desktop) takes from the site: the same drawings, and the same icon for the
 * same kind of file. The file it ships is written from here, and a test fails when the two differ.
 */
export function desktopIcons(): string {
  const lines = Object.fromEntries(Object.entries(actions).map(([name, d]) => [name, [{ part: 'line', d }]]))
  return `${JSON.stringify({ shapes: { ...iconShapes, ...own, ...lines }, kinds: extensions }, null, 2)}\n`
}
