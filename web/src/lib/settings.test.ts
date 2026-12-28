import { draftsAfter } from './settings'
import { describe, expect, it } from 'vitest'
import type { SettingView } from './contracts'
import { ApiError } from './api'
import { descriptionKey, fileOnlyKey, filterSettings, groupSettings, nameOf, needsReauthentication, sectionOf } from './settings'

function setting(key: string, value: string | null = '1'): SettingView {
  return {
    key,
    kind: 'number',
    value,
    defaultValue: value,
    source: 'default',
    locked: false,
    sensitive: false,
    lockReason: null,
    isSecret: false,
    isSet: value !== null,
    appliesAtOnce: true,
    waitsForRestart: false,
    choices: [],
  }
}

describe('settings', () => {
  it('names the section without the Tidhold prefix and joins nested sections', () => {
    expect(sectionOf('Tidhold:RateLimiting:PermitLimit')).toBe('RateLimiting')
    expect(sectionOf('Tidhold:Notifications:Ntfy:Url')).toBe('Notifications: Ntfy')
    expect(nameOf('Tidhold:Notifications:Ntfy:Url')).toBe('Url')
  })

  it('groups settings by section in key order', () => {
    const groups = groupSettings([setting('Tidhold:Trash:RetentionDays'), setting('Tidhold:RateLimiting:Window'), setting('Tidhold:RateLimiting:PermitLimit')])

    expect(groups.map((group) => group.section)).toEqual(['RateLimiting', 'Trash'])
    expect(groups[0].settings.map((entry) => nameOf(entry.key))).toEqual(['PermitLimit', 'Window'])
  })

  it('filters on every word of the key or the value', () => {
    const all = [setting('Tidhold:RateLimiting:PermitLimit', '300'), setting('Tidhold:Trash:RetentionDays', '30')]

    expect(filterSettings(all, 'trash').map((entry) => entry.key)).toEqual(['Tidhold:Trash:RetentionDays'])
    expect(filterSettings(all, 'rate 300')).toHaveLength(1)
    expect(filterSettings(all, '  ')).toHaveLength(2)
  })

  it('also finds a setting by the words of its description', () => {
    const all = [setting('Tidhold:SignInProtection:AccountMaxFailures'), setting('Tidhold:Trash:RetentionDays')]
    const describe = (key: string) => (key.endsWith('AccountMaxFailures') ? 'Failed sign-ins that lock an account.' : 'Days in the trash.')

    expect(filterSettings(all, 'lock account', describe).map((entry) => entry.key)).toEqual(['Tidhold:SignInProtection:AccountMaxFailures'])
  })

  it('names the description and the file-only reason of a setting in the translation files', () => {
    expect(descriptionKey('Tidhold:Trash:RetentionDays')).toBe('settings.description.Tidhold:Trash:RetentionDays')
    expect(fileOnlyKey('access')).toBe('settings.file-only.access')
    expect(fileOnlyKey(null)).toBe('settings.file-only')
  })

  it('tells a refusal that asks for the password again from other refusals', () => {
    expect(needsReauthentication(new ApiError(403, { type: 'reauthentication-required' }))).toBe(true)
    expect(needsReauthentication(new ApiError(403, { detail: 'Only in the settings file.' }))).toBe(false)
    expect(needsReauthentication(new Error('reauthentication-required'))).toBe(false)
  })
})

describe('draftsAfter', () => {
  const setting = (key: string, value: string, isSecret = false) => ({ key, value: isSecret ? null : value, isSecret }) as SettingView

  it('draftsAfter_WhenOneSettingIsSaved_KeepsWhatWasTypedInTheOthers', () => {
    const before = [setting('a', '1'), setting('b', '2'), setting('c', '3'), setting('s', '', true)]
    const drafts = { a: '10', b: '20', c: '3', s: 'typed' }

    expect(draftsAfter([setting('a', '10'), setting('b', '2'), setting('c', '30'), setting('s', '', true)], before, drafts, 'a')).toEqual({ a: '10', b: '20', c: '30', s: 'typed' })
  })
})
