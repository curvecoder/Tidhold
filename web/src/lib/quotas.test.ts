import { describe, expect, it } from 'vitest'
import type { SettingView } from './contracts'
import { accountDefaults, limitFields, limitFromFields, limitSetting, parseLimit, parseRequestLimit, usageText, usedShare } from './quotas'

const gigabyte = 1024 ** 3

describe('parseLimit', () => {
  it.each([
    ['', null],
    ['  ', null],
    ['0', 0],
    ['10', 10 * gigabyte],
    ['10 GB', 10 * gigabyte],
    ['1.5 gb', 1.5 * gigabyte],
    ['1,5 GB', 1.5 * gigabyte],
    ['500 MB', 500 * 1024 ** 2],
    ['2TB', 2 * 1024 ** 4],
    ['100 KB', 100 * 1024],
  ])('parseLimit_WhenTextIs%s_Returns%s', (text, bytes) => {
    expect(parseLimit(text)).toBe(bytes)
  })

  it.each(['-1', 'ten', '5 PB', '1.2.3 GB'])('parseLimit_WhenTextIs%s_ReturnsUndefined', (text) => {
    expect(parseLimit(text)).toBeUndefined()
  })
})

describe('usageText', () => {
  it('usageText_WhenThereIsALimit_GivesUsedOfLimit', () => {
    expect(usageText(3 * 1024 ** 2, 10 * gigabyte, 'en')).toBe('3 MB of 10 GB')
  })

  it('usageText_WhenThereIsNoLimit_GivesUsedOnly', () => {
    expect(usageText(512, null, 'en')).toBe('512 B used')
  })
})

describe('limitSetting', () => {
  it.each([
    [null, 'Default'],
    [0, 'No limit'],
    [5 * gigabyte, '5 GB'],
  ])('limitSetting_WhenQuotaIs%s_Returns%s', (quota, text) => {
    expect(limitSetting(quota, 'en')).toBe(text)
  })
})

describe('limitFields', () => {
  it.each([
    [null, '', 'GB'],
    [0, '0', 'GB'],
    [2 * gigabyte, '2', 'GB'],
    [500 * 1024 ** 2, '500', 'MB'],
    [1.5 * gigabyte, '1536', 'MB'],
    [3 * 1024 ** 4, '3', 'TB'],
    [100 * 1024, '0.1', 'MB'],
  ])('limitFields_WhenQuotaIs%s_GivesAmount%sIn%s', (quota, amount, unit) => {
    expect(limitFields(quota)).toEqual({ amount, unit })
  })
})

describe('limitFromFields', () => {
  it.each([
    ['', 'GB', null],
    ['  ', 'MB', null],
    ['0', 'TB', 0],
    ['2', 'GB', 2 * gigabyte],
    ['1,5', 'GB', 1.5 * gigabyte],
    ['500', 'MB', 500 * 1024 ** 2],
    ['1', 'TB', 1024 ** 4],
  ] as const)('limitFromFields_WhenAmountIs%sIn%s_Returns%s', (amount, unit, bytes) => {
    expect(limitFromFields(amount, unit)).toBe(bytes)
  })

  it.each(['-1', 'ten', '2 GB', '1.2.3'])('limitFromFields_WhenAmountIs%s_ReturnsUndefined', (amount) => {
    expect(limitFromFields(amount, 'GB')).toBeUndefined()
  })
})

describe('parseRequestLimit', () => {
  it.each([
    ['', null],
    [' ', null],
    ['1', 1],
    [' 300 ', 300],
  ])('parseRequestLimit_WhenTextIs%s_Returns%s', (text, permits) => {
    expect(parseRequestLimit(text)).toBe(permits)
  })

  it.each(['0', '1.5', '-3', 'many'])('parseRequestLimit_WhenTextIs%s_ReturnsUndefined', (text) => {
    expect(parseRequestLimit(text)).toBeUndefined()
  })
})

describe('accountDefaults', () => {
  const setting = (key: string, value: string | null, defaultValue: string | null): SettingView => ({
    key,
    kind: 'number',
    value,
    defaultValue,
    source: 'default',
    locked: false,
    sensitive: false,
    lockReason: null,
    isSecret: false,
    isSet: value !== null,
    appliesAtOnce: true,
    waitsForRestart: false,
    choices: [],
  })

  it('accountDefaults_WhenBothSettingsAreListed_ReadsTheirValues', () => {
    const settings = [setting('Tidhold:Quotas:DefaultBytes', '10737418240', '0'), setting('Tidhold:RateLimiting:PermitLimit', null, '300')]

    expect(accountDefaults(settings)).toEqual({ quotaBytes: 10 * gigabyte, permits: 300 })
  })

  it('accountDefaults_WhenTheSettingsAreMissing_KnowsNeither', () => {
    expect(accountDefaults([setting('Tidhold:Other:Value', '1', '1')])).toEqual({ quotaBytes: null, permits: null })
  })
})

describe('usedShare', () => {
  it('usedShare_WhenThereIsALimit_GivesThePercentUsed', () => {
    expect(usedShare(25, 100)).toBe(25)
  })

  it('usedShare_WhenTheAccountIsOverItsLimit_StopsAtAHundred', () => {
    expect(usedShare(150, 100)).toBe(100)
  })

  it.each([null, 0])('usedShare_WhenTheLimitIs%s_ReturnsNull', (limit) => {
    expect(usedShare(10, limit)).toBeNull()
  })

  it('usedShare_WhenAlmostNothingIsUsed_ShowsAtLeastOnePercent', () => {
    expect(usedShare(1, 1000 * gigabyte)).toBe(1)
  })

  it('usedShare_WhenNothingIsUsed_GivesZero', () => {
    expect(usedShare(0, gigabyte)).toBe(0)
  })
})
