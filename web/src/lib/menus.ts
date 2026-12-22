/**
 * Keyboard of a menu (WAI-ARIA menu button pattern): the arrows move through the items and wrap around, Home and End
 * jump to the ends. Returns the index of the item to focus, or undefined when the key does not move the focus.
 */
export function menuIndexAfter(key: string, current: number, count: number): number | undefined {
  if (count === 0) {
    return undefined
  }

  switch (key) {
    case 'ArrowDown':
      return current < 0 ? 0 : (current + 1) % count
    case 'ArrowUp':
      return current <= 0 ? count - 1 : current - 1
    case 'Home':
      return 0
    case 'End':
      return count - 1
    default:
      return undefined
  }
}

/**
 * Keeps the focus inside an open drawer: Tab past the last element comes back to the first, Shift+Tab before the first
 * goes to the last. Returns the index to focus, or undefined when the browser can move the focus itself.
 */
export function trapIndexAfter(current: number, count: number, backwards: boolean): number | undefined {
  if (count === 0) {
    return undefined
  }

  if (current < 0) {
    return backwards ? count - 1 : 0
  }

  if (backwards) {
    return current === 0 ? count - 1 : undefined
  }

  return current === count - 1 ? 0 : undefined
}
