import { describe, expect, it } from 'vitest'
import type { SettingView } from './contracts'
import { filterSettings, groupSettings, nameOf, sectionOf } from './settings'

function setting(key: string, value: string | null = '1'): SettingView {
  return {
    key,
    kind: 'number',
    value,
    defaultValue: value,
    source: 'default',
    locked: false,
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
})
