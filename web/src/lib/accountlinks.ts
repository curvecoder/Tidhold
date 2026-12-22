import type { AccountLinkDetails } from './contracts'

type Translate = (key: string, values?: Record<string, string | number>) => string

/** Title of the page an account link opens: a welcome for an invitation, otherwise what the link is for. */
export function accountLinkTitle(details: AccountLinkDetails, t: Translate): string {
  switch (details.purpose) {
    case 'invitation':
      return t('link-screen.welcome', { name: details.displayName })
    case 'administrator-recovery':
      return t('link-screen.recover')
    default:
      return t('link-screen.choose-password')
  }
}
