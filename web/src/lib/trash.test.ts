import { describe, expect, it } from 'vitest'
import type { TrashEntry } from './contracts'
import { deletedWhat, expiryText, isCollection, placeText } from './trash'

const now = new Date('2026-12-20T10:00:00Z')

describe('expiryText', () => {
  it.each([
    ['2027-01-19T10:00:00Z', 'Deleted for good in 30 days'],
    ['2026-12-21T09:00:00Z', 'Deleted for good in 1 day'],
    ['2026-12-20T18:00:00Z', 'Deleted for good within a day'],
    ['2026-12-19T10:00:00Z', 'Deleted for good at the next clean-up'],
  ])('expiryText_WhenItExpiresAt%s_Returns%s', (expiresAt, text) => {
    expect(expiryText(expiresAt, now)).toBe(text)
  })
})

function entry(kind: TrashEntry['kind'], name: string, path: string | null, count: number | null = null): TrashEntry {
  return {
    id: '1',
    name,
    path,
    isFolder: kind === 'folder',
    size: 10,
    deletedBy: 'ana',
    deletedAt: '2026-12-20T10:00:00Z',
    expiresAt: '2027-01-19T10:00:00Z',
    kind,
    count,
  }
}

describe('trash entries', () => {
  it.each([
    [entry('file', 'a.txt', 'Docs/a.txt'), 'Docs'],
    [entry('file', 'a.txt', 'a.txt'), 'Your files'],
    [entry('calendar', 'Work', null, 3), 'Calendars and contacts · 3 events'],
    [entry('addressbook', 'Family', null, 1), 'Calendars and contacts · 1 contact'],
  ])('placeText_WhenTheEntryIs%#_SaysWhereItWas', (item, text) => {
    expect(placeText(item)).toBe(text)
  })

  it.each([
    [entry('file', 'a.txt', 'a.txt'), 'a.txt'],
    [entry('folder', 'Album', 'Album'), 'the folder Album and everything in it'],
    [entry('calendar', 'Work', null, 3), 'the calendar Work and its events'],
    [entry('addressbook', 'Family', null, 1), 'the address book Family and its contacts'],
  ])('deletedWhat_WhenTheEntryIs%#_NamesWhatIsDeletedForGood', (item, text) => {
    expect(deletedWhat(item)).toBe(text)
  })

  it('isCollection_WhenTheEntryIsACalendarOrAnAddressBook_ReturnsTrue', () => {
    expect([entry('calendar', 'W', null, 0), entry('addressbook', 'F', null, 0), entry('folder', 'A', 'A')].map(isCollection)).toEqual([true, true, false])
  })
})
