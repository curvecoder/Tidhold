import { describe, expect, it } from 'vitest'
import { collectionAddress, groupByKind, importAccept, importReasonKey, pimAddress } from './collections'
import type { OwnedCollection } from './contracts'

describe('pimAddress', () => {
  it('pimAddress_WhenTheSiteIsGiven_ReturnsThePrincipalClientsStartFrom', () => {
    expect(pimAddress('https://cloud.example.org')).toBe('https://cloud.example.org/dav-principal/')
  })
})

describe('collectionAddress', () => {
  it('collectionAddress_WhenTheServerGivesAPath_ReturnsTheFullAddress', () => {
    expect(collectionAddress('https://cloud.example.org', '/dav-calendars/0123456789abcdef0123456789abcdef/')).toBe(
      'https://cloud.example.org/dav-calendars/0123456789abcdef0123456789abcdef/',
    )
  })
})

describe('groupByKind', () => {
  it('groupByKind_WhenBothKindsAreListed_PutsCalendarsFirstEachByName', () => {
    const collection = (name: string, kind: OwnedCollection['kind']): OwnedCollection => ({ id: name, kind, name, color: null, href: `/${name}/`, grants: [] })

    const grouped = groupByKind([collection('Work', 'calendar'), collection('Friends', 'addressbook'), collection('Family', 'calendar')])

    expect(grouped.map((entry) => entry.name)).toEqual(['Family', 'Work', 'Friends'])
  })
})

describe('importAccept', () => {
  it('importAccept_WhenTheCollectionIsACalendar_OffersCalendarFiles', () => {
    expect(importAccept('calendar')).toBe('.ics,.ical,.ifb,text/calendar')
  })

  it('importAccept_WhenTheCollectionIsAnAddressBook_OffersContactFiles', () => {
    expect(importAccept('addressbook')).toBe('.vcf,.vcard,text/vcard,text/x-vcard')
  })
})

describe('importReasonKey', () => {
  it('importReasonKey_WhenTheServerGivesAKnownReason_ReturnsItsKey', () => {
    expect(importReasonKey('unsupported-version')).toBe('calendars.import.reason.unsupported-version')
  })

  it('importReasonKey_WhenTheReasonIsUnknown_FallsBackToNotValid', () => {
    expect(importReasonKey('something-new')).toBe('calendars.import.reason.not-valid')
  })
})
