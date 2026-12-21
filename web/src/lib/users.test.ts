import { describe, expect, it } from 'vitest'
import type { UserSummary } from './contracts'
import { hasSecondFactors, secondFactors, userStatus } from './users'

const user = (changes: Partial<UserSummary> = {}): UserSummary => ({
  id: '1',
  userName: 'eve',
  displayName: 'Eve',
  isAdministrator: false,
  isDisabled: false,
  invitationPending: false,
  twoFactorEnabled: false,
  passkeyCount: 0,
  lockedUntil: null,
  quotaBytes: null,
  limitBytes: null,
  usedBytes: 0,
  requestLimit: null,
  ...changes,
})

describe('userStatus', () => {
  it.each([
    [{ isDisabled: true, invitationPending: true }, 'Disabled'],
    [{ invitationPending: true }, 'Invited'],
    [{}, 'Active'],
  ])('userStatus_WhenTheAccountIs%o_Returns%s', (changes, status) => {
    expect(userStatus(user(changes))).toBe(status)
  })

  it('userStatus_WhenTheAccountIsLocked_NamesTheEnd', () => {
    expect(userStatus(user({ lockedUntil: '2026-12-21T10:00:00Z' }))).toMatch(/^Locked until /)
  })
})

describe('secondFactors', () => {
  it('secondFactors_WhenThereAreNone_ReturnsNone', () => {
    expect(secondFactors(user())).toBe('None')
    expect(hasSecondFactors(user())).toBe(false)
  })

  it('secondFactors_WhenBothKindsAreSet_ListsThem', () => {
    const account = user({ twoFactorEnabled: true, passkeyCount: 2 })

    expect(secondFactors(account)).toBe('Authenticator app, 2 passkey(s)')
    expect(hasSecondFactors(account)).toBe(true)
  })
})
