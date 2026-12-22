import { describe, expect, it } from 'vitest'
import type { UserSummary } from './contracts'
import { accountLabel, apiTokensText, hasSecondFactors, panelParts, secondFactors, userStatus } from './users'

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
  isServiceAccount: false,
  apiTokenCount: 0,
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

describe('service accounts', () => {
  it('secondFactors_WhenTheAccountIsAService_ReturnsADashInsteadOfNone', () => {
    expect(secondFactors(user({ isServiceAccount: true }))).toBe('–')
  })

  it('panelParts_WhenTheAccountIsAPerson_ShowsTheWholePanelAndNoServiceTokens', () => {
    expect(panelParts(user())).toEqual({ role: true, password: true, limits: true, secondFactors: true, serviceTokens: false })
  })

  it('panelParts_WhenTheAccountIsAService_HidesWhatNeedsAPersonAndShowsItsTokens', () => {
    expect(panelParts(user({ isServiceAccount: true }))).toEqual({ role: false, password: false, limits: false, secondFactors: false, serviceTokens: true })
  })

  it('apiTokensText_WhenTheAccountHoldsTokens_GivesTheCount', () => {
    expect(apiTokensText(user({ apiTokenCount: 3 }))).toBe('API tokens: 3')
  })
})

describe('accountLabel', () => {
  it('accountLabel_WhenTheAccountIsAPerson_ReturnsTheUserName', () => {
    expect(accountLabel(user())).toBe('eve')
  })

  it('accountLabel_WhenTheAccountIsAService_ReturnsTheDisplayNameBecauseItsUserNameIsGenerated', () => {
    expect(accountLabel(user({ isServiceAccount: true, userName: 'service-3fa9c1', displayName: 'Home Assistant' }))).toBe('Home Assistant')
  })
})
