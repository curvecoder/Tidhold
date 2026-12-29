import { describe, expect, it } from 'vitest'
import { activitySentence, randomTopic } from './activity'
import type { ActivityEntry } from './contracts'

const texts: Record<string, string> = {
  'activity.someone': 'Someone',
  'activity.shared': '{actor} shared {target} with you.',
  'activity.file-changed': '{actor} changed {target}.',
  'activity.files-added.one': '{actor} added a file to {target}.',
  'activity.files-added.other': '{actor} added {count} files to {target}.',
  'activity.drop-received.one': 'A file was received through the link to {target}.',
  'activity.drop-received.other': '{count} files were received through the link to {target}.',
  'activity.link-expiring': 'The link to {target} expires soon.',
  'activity.setting-changed': '{actor} changed the setting {target}.',
  'activity.allowed-networks-changed.administration': '{actor} changed the networks allowed to reach administration.',
  'activity.allowed-networks-changed.signed-in-area': '{actor} changed the networks allowed to reach the signed-in area.',
  'activity.address-banned': 'The network {target} was banned after repeated sign-in lockouts.',
  'activity.lockdown-started': 'The server was put in lockdown. Only administrators can sign in.',
  'activity.lockdown-lifted': '{actor} lifted the lockdown.',
  'activity.administrator-recovered': 'The administrator account {target} was taken back with a recovery link.',
  'activity.protected-change-refused': '{actor} tried to change the protected folder {target}.',
  'activity.protected-change-refused.own': 'A device of yours tried to change the protected folder {target}.',
  'activity.other': 'Something happened in {target}.',
}

const fill = (key: string, values: Record<string, string | number> = {}) =>
  (texts[key] ?? key).replace(/\{(\w+)\}/g, (whole, name: string) => (name in values ? String(values[name]) : whole))
const t = (key: string, values?: Record<string, string | number>) => fill(key, values)
const tn = (key: string, count: number, values: Record<string, string | number> = {}) =>
  fill(`${key}.${count === 1 ? 'one' : 'other'}`, { count, ...values })

function entry(kind: string, count = 1, actor: string | null = 'ana', target = 'Holidays'): ActivityEntry {
  return { id: 1, kind, actor, target, count, createdAt: '2026-12-21T10:00:00Z', read: false }
}

describe('activitySentence', () => {
  it.each([
    [entry('shared'), 'ana shared Holidays with you.'],
    [entry('files-added'), 'ana added a file to Holidays.'],
    [entry('file-changed', 3), 'ana changed Holidays.'],
    [entry('files-added', 3), 'ana added 3 files to Holidays.'],
    [entry('protected-change-refused', 3), 'ana tried to change the protected folder Holidays.'],
    [entry('protected-change-refused', 3, null), 'A device of yours tried to change the protected folder Holidays.'],
    [entry('drop-received', 1, null), 'A file was received through the link to Holidays.'],
    [entry('drop-received', 2, null), '2 files were received through the link to Holidays.'],
    [entry('link-expiring', 1, null), 'The link to Holidays expires soon.'],
    [entry('setting-changed'), 'ana changed the setting Holidays.'],
    [entry('allowed-networks-changed', 1, 'ana', 'administration'), 'ana changed the networks allowed to reach administration.'],
    [entry('allowed-networks-changed', 1, 'tidholdctl', 'signed-in-area'), 'tidholdctl changed the networks allowed to reach the signed-in area.'],
    [entry('allowed-networks-changed', 1, 'ana', 'elsewhere'), 'Something happened in elsewhere.'],
    [entry('address-banned', 1, null, '203.0.113.9/32'), 'The network 203.0.113.9/32 was banned after repeated sign-in lockouts.'],
    [entry('lockdown-started', 1, 'tidholdctl', ''), 'The server was put in lockdown. Only administrators can sign in.'],
    [entry('lockdown-lifted', 1, 'ana', ''), 'ana lifted the lockdown.'],
    [entry('administrator-recovered', 1, null, 'root'), 'The administrator account root was taken back with a recovery link.'],
    [entry('shared', 1, null), 'Someone shared Holidays with you.'],
    [entry('renamed'), 'Something happened in Holidays.'],
  ])('activitySentence_WhenTheEntryIs%#_ReturnsItsSentence', (given, sentence) => {
    expect(activitySentence(given, t, tn)).toBe(sentence)
  })
})

describe('randomTopic', () => {
  it('randomTopic_WhenCalled_ReturnsLettersAndDigitsOfTheLength', () => {
    expect(randomTopic(24)).toMatch(/^[A-Za-z0-9]{24}$/)
  })

  it('randomTopic_WhenCalledTwice_ReturnsDifferentTopics', () => {
    expect(randomTopic(24)).not.toBe(randomTopic(24))
  })

  it('randomTopic_WhenABytePastTheLastFullRangeComes_DrawsAgainInsteadOfFavouringTheFirstLetters', () => {
    const draws = [new Uint8Array([248, 0]), new Uint8Array([61, 255])]
    const fill = (bytes: Uint8Array<ArrayBuffer>) => {
      bytes.fill(0)
      bytes.set((draws.shift() ?? new Uint8Array([1])).subarray(0, bytes.length))
      return bytes
    }

    expect(randomTopic(2, fill)).toBe('A9')
  })
})
