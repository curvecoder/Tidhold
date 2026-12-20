import { describe, expect, it } from 'vitest'
import { limitSetting, parseLimit, usageText } from './quotas'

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
