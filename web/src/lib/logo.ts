import { iconShapes } from './icons'

// Between the two accents of the site, so that it reads on a light and on a dark tab.
const hue = '#2b7d95'

/** The favicon, from which scripts/Render-AppIcons.ps1 draws the icons of the installed applications. */
export function logoSvg(): string {
  const paths = iconShapes.logo.map(({ part, d }) => `<path d="${d}" fill="${part === 'fill' ? hue : '#fff'}"/>`).join('')
  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="2 2 20 20">${paths}</svg>\n`
}
