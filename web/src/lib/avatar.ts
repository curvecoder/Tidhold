/**
 * The letters of the avatar that opens the account menu: the first letter of the first and of the last word of the
 * name. Split by code point, so a letter outside the basic plane or an emoji is never cut in half.
 */
export function initialsOf(displayName: string): string {
  const words = displayName.trim().split(/[\s-]+/).filter((word) => word !== '')
  if (words.length === 0) {
    return '?'
  }

  const first = (word: string) => [...word][0].toLocaleUpperCase()
  return words.length === 1 ? first(words[0]) : first(words[0]) + first(words[words.length - 1])
}
