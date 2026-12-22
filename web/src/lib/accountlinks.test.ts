import { describe, expect, it } from 'vitest'
import { accountLinkTitle } from './accountlinks'
import type { AccountLinkDetails } from './contracts'

const t = (key: string, values?: Record<string, string | number>) => (values === undefined ? key : `${key} ${JSON.stringify(values)}`)

function details(purpose: AccountLinkDetails['purpose']): AccountLinkDetails {
  return { purpose, userName: 'ana', displayName: 'Ana', expiresAt: '2026-12-22T10:00:00Z' }
}

describe('accountLinkTitle', () => {
  it.each([
    ['invitation', 'link-screen.welcome {"name":"Ana"}'],
    ['password-reset', 'link-screen.choose-password'],
    ['administrator-recovery', 'link-screen.recover'],
  ] as const)('accountLinkTitle_WhenThePurposeIs%s_ReturnsItsTitle', (purpose, title) => {
    expect(accountLinkTitle(details(purpose), t)).toBe(title)
  })
})
