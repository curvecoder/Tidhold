import { describe, expect, it } from 'vitest'
import { initialsOf } from './avatar'

describe('initialsOf', () => {
  it.each([
    ['Claire Martin', 'CM'],
    ['claire', 'C'],
    ['  Jean-Paul   Sartre  ', 'JS'],
    ['Anne Marie Louise Dupont', 'AD'],
    ['élodie durand', 'ÉD'],
  ])('initialsOf_WhenTheNameIs%s_Returns%s', (name, expected) => {
    expect(initialsOf(name)).toBe(expected)
  })

  it('initialsOf_WhenTheNameStartsWithAnEmoji_KeepsTheWholeCharacter', () => {
    expect(initialsOf('🎵 Music')).toBe('🎵M')
  })

  it('initialsOf_WhenTheNameIsEmpty_ReturnsAQuestionMark', () => {
    expect(initialsOf('   ')).toBe('?')
  })
})
