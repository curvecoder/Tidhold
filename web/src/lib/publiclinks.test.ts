import { describe, expect, it } from 'vitest'
import type { LinkOverviewEntry } from './contracts'
import { expiryDateBounds, expiryOnDate, filterLinks, linkState, proposedExpiryDate, sortLinks, targetFolder } from './publiclinks'

const link = (overrides: Partial<LinkOverviewEntry> = {}): LinkOverviewEntry => ({
  id: 'a',
  path: 'Photos/beach.jpg',
  name: 'beach.jpg',
  isFolder: false,
  createdAt: '2026-12-01T10:00:00Z',
  expiresAt: '2026-12-30T10:00:00Z',
  expired: false,
  hasPassword: false,
  downloadLimit: null,
  downloads: 0,
  isDrop: false,
  dropLimitBytes: null,
  droppedBytes: 0,
  ...overrides,
})

describe('linkState', () => {
  it('linkState_WhenTheServerSaysTheLinkExpired_ReturnsExpired', () => {
    expect(linkState(link({ expired: true, downloadLimit: 1, downloads: 1 }))).toBe('expired')
  })

  it('linkState_WhenTheDownloadLimitIsReached_ReturnsUsedUp', () => {
    expect(linkState(link({ downloadLimit: 3, downloads: 3 }))).toBe('used-up')
  })

  it('linkState_WhenADropLinkReceivedItsAmount_ReturnsUsedUp', () => {
    expect(linkState(link({ isDrop: true, isFolder: true, dropLimitBytes: 100, droppedBytes: 100 }))).toBe('used-up')
  })

  it('linkState_WhenTheLinkStillWorks_ReturnsActive', () => {
    expect(linkState(link({ downloadLimit: 3, downloads: 2 }))).toBe('active')
  })
})

describe('sortLinks', () => {
  it('sortLinks_WhenLinksAreMixed_PutsWorkingLinksFirstBySoonestExpiryThenExpiredOnesByLatestExpiry', () => {
    const links = [
      link({ id: 'old', expired: true, expiresAt: '2026-11-01T10:00:00Z' }),
      link({ id: 'late', expiresAt: '2027-02-01T10:00:00Z' }),
      link({ id: 'recent', expired: true, expiresAt: '2026-12-20T10:00:00Z' }),
      link({ id: 'used', downloadLimit: 1, downloads: 1, expiresAt: '2026-12-24T10:00:00Z' }),
      link({ id: 'soon', expiresAt: '2026-12-25T10:00:00Z' }),
    ]

    expect(sortLinks(links).map((entry) => entry.id)).toEqual(['soon', 'late', 'used', 'recent', 'old'])
  })

  it('sortLinks_WhenCalled_LeavesTheGivenListAsItWas', () => {
    const links = [link({ id: 'b', expired: true }), link({ id: 'a' })]

    sortLinks(links)

    expect(links.map((entry) => entry.id)).toEqual(['b', 'a'])
  })
})

describe('filterLinks', () => {
  const links = [link({ id: 'on' }), link({ id: 'used', downloadLimit: 1, downloads: 1 }), link({ id: 'off', expired: true })]

  it.each([
    ['all', ['on', 'used', 'off']],
    ['working', ['on', 'used']],
    ['expired', ['off']],
  ] as const)('filterLinks_WhenTheFilterIs%s_KeepsTheMatchingLinks', (filter, expected) => {
    expect(filterLinks(links, filter).map((entry) => entry.id)).toEqual(expected)
  })
})

describe('targetFolder', () => {
  it('targetFolder_WhenTheLinkIsToAFile_ReturnsItsFolder', () => {
    expect(targetFolder(link({ path: 'Photos/2026/beach.jpg' }))).toBe('Photos/2026')
  })

  it('targetFolder_WhenTheFileIsAtTheTopOfTheHome_ReturnsTheHome', () => {
    expect(targetFolder(link({ path: 'beach.jpg' }))).toBe('')
  })

  it('targetFolder_WhenTheLinkIsToAFolder_ReturnsTheFolderItself', () => {
    expect(targetFolder(link({ path: 'Photos/Party', isFolder: true }))).toBe('Photos/Party')
  })
})

describe('expiryDateBounds', () => {
  it('expiryDateBounds_WhenGivenTheLongestLifetime_GoesFromTomorrowToThatManyDaysAway', () => {
    expect(expiryDateBounds(new Date(2026, 11, 22, 15, 30), 90)).toEqual({ min: '2026-12-23', max: '2027-03-22' })
  })
})

describe('expiryOnDate', () => {
  const now = new Date(2026, 11, 22, 15, 30)

  it('expiryOnDate_WhenADayIsChosen_KeepsTheTimeOfDayOfNow', () => {
    expect(expiryOnDate('2027-01-05', now, 90)).toBe(new Date(2027, 0, 5, 15, 30).toISOString())
  })

  it('expiryOnDate_WhenTheLastDayIsChosen_StaysWithinTheLongestLifetime', () => {
    const expiry = expiryOnDate('2027-03-22', now, 90)

    expect(expiry).not.toBeNull()
    expect(new Date(expiry ?? '').getTime()).toBeLessThanOrEqual(now.getTime() + 90 * 24 * 60 * 60 * 1000)
  })

  it.each(['2026-12-22', '2027-03-23', 'not a date', ''])('expiryOnDate_WhenTheDayIs%sOutsideTheBounds_ReturnsNull', (date) => {
    expect(expiryOnDate(date, now, 90)).toBeNull()
  })
})

describe('proposedExpiryDate', () => {
  const now = new Date(2026, 11, 22, 15, 30)

  it('proposedExpiryDate_WhenTheLinkExpired_ProposesTheDefaultLifetimeFromToday', () => {
    expect(proposedExpiryDate(new Date(2026, 11, 1).toISOString(), now, 7, 90)).toBe('2026-12-29')
  })

  it('proposedExpiryDate_WhenTheLinkStillWorks_ProposesTheDefaultLifetimeAfterItsExpiry', () => {
    expect(proposedExpiryDate(new Date(2026, 11, 25, 9, 0).toISOString(), now, 7, 90)).toBe('2027-01-01')
  })

  it('proposedExpiryDate_WhenThatGoesBeyondTheLongestLifetime_ProposesTheLastDayAllowed', () => {
    expect(proposedExpiryDate(new Date(2027, 2, 20).toISOString(), now, 7, 90)).toBe('2027-03-22')
  })
})
