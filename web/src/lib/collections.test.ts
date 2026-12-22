import { describe, expect, it } from 'vitest'
import { collectionAddress, groupByKind, pimAddress } from './collections'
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
