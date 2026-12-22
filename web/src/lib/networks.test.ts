import { describe, expect, it } from 'vitest'
import type { BlockedNetworkSummary } from './contracts'
import { blockReason, containsAddress, timeSpanHours, withNetwork, withoutNetwork } from './networks'

const t = (key: string, values: Record<string, string | number> = {}) =>
  key === 'block-list.automatic-reason' ? `${values.lockouts} lockouts in ${values.hours} h` : key

function blocked(overrides: Partial<BlockedNetworkSummary>): BlockedNetworkSummary {
  return {
    id: '1',
    network: '203.0.113.9/32',
    reason: 'scanner',
    createdAt: '2026-12-22T10:00:00Z',
    expiresAt: null,
    automatic: false,
    lockouts: null,
    lockoutWindow: null,
    ...overrides,
  }
}

describe('timeSpanHours', () => {
  it.each([
    ['1.00:00:00', 24],
    ['12:00:00', 12],
    ['00:30:00', 0.5],
    ['2.06:00:00', 54],
  ])('timeSpanHours_WhenTheServerSends%s_ReturnsTheHours', (span, hours) => {
    expect(timeSpanHours(span)).toBe(hours)
  })

  it('timeSpanHours_WhenTheTextIsNotATimeSpan_ReturnsNull', () => {
    expect(timeSpanHours('soon')).toBeNull()
  })
})

describe('blockReason', () => {
  it('blockReason_WhenTheBanIsAutomatic_TellsTheLockoutsAndTheWindow', () => {
    expect(blockReason(blocked({ automatic: true, reason: '', lockouts: 3, lockoutWindow: '1.00:00:00' }), t)).toBe('3 lockouts in 24 h')
  })

  it('blockReason_WhenAnAdministratorBlocked_ReturnsTheirReason', () => {
    expect(blockReason(blocked({}), t)).toBe('scanner')
  })
})

describe('withNetwork', () => {
  it('withNetwork_WhenTheNetworkIsNew_AddsItTrimmed', () => {
    expect(withNetwork(['10.0.0.0/8'], ' 192.168.1.0/24 ')).toEqual(['10.0.0.0/8', '192.168.1.0/24'])
  })

  it('withNetwork_WhenTheNetworkIsAlreadyThere_LeavesTheListAsItIs', () => {
    expect(withNetwork(['10.0.0.0/8'], '10.0.0.0/8')).toEqual(['10.0.0.0/8'])
  })

  it('withNetwork_WhenTheTextIsBlank_LeavesTheListAsItIs', () => {
    expect(withNetwork(['10.0.0.0/8'], '  ')).toEqual(['10.0.0.0/8'])
  })
})

describe('withoutNetwork', () => {
  it('withoutNetwork_WhenTheNetworkIsThere_RemovesIt', () => {
    expect(withoutNetwork(['10.0.0.0/8', '192.168.1.0/24'], '10.0.0.0/8')).toEqual(['192.168.1.0/24'])
  })
})

describe('containsAddress', () => {
  it.each([
    [['127.0.0.1/32'], '127.0.0.1', true],
    [['127.0.0.1'], '127.0.0.1', true],
    [['2001:db8::7/128'], '2001:db8::7', true],
    [['10.0.0.0/8'], '127.0.0.1', false],
    [['127.0.0.10/32'], '127.0.0.1', false],
  ])('containsAddress_WhenTheListIs%j_SaysWhetherTheSingleAddressIsThere', (networks, address, expected) => {
    expect(containsAddress(networks, address)).toBe(expected)
  })
})
