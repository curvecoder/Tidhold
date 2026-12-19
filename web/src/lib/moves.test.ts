import { describe, expect, it } from 'vitest'
import type { HomeMoveSummary } from './contracts'
import { canCancel, isRunning, moveStatus } from './moves'

function move(overrides: Partial<HomeMoveSummary>): HomeMoveSummary {
  return {
    id: 'm',
    userId: 'u',
    userName: 'alice',
    sourceLocation: 'Default',
    targetLocation: 'Big disk',
    state: 'queued',
    bytesTotal: 0,
    bytesCopied: 0,
    error: null,
    oldCopyKept: false,
    requestedAt: '2026-12-19T10:00:00Z',
    finishedAt: null,
    ...overrides,
  }
}

describe('moveStatus', () => {
  it('shows the share copied while copying', () => {
    expect(moveStatus(move({ state: 'copying', bytesTotal: 2048, bytesCopied: 1024 }), 'en')).toBe('Copying: 50% of 2 KB')
  })

  it('caps the share at 100 when changed files are copied again', () => {
    expect(moveStatus(move({ state: 'copying', bytesTotal: 100, bytesCopied: 150 }), 'en')).toBe('Copying: 100% of 100 B')
  })

  it('shows zero before the size is known', () => {
    expect(moveStatus(move({ state: 'copying' }), 'en')).toBe('Copying: 0% of 0 B')
  })

  it('names every other state', () => {
    expect(moveStatus(move({ state: 'queued' }), 'en')).toBe('Waiting')
    expect(moveStatus(move({ state: 'switched' }), 'en')).toBe('Finishing')
    expect(moveStatus(move({ state: 'done' }), 'en')).toBe('Done')
    expect(moveStatus(move({ state: 'failed' }), 'en')).toBe('Failed')
    expect(moveStatus(move({ state: 'cancelled' }), 'en')).toBe('Cancelled')
  })
})

describe('isRunning and canCancel', () => {
  it('treats waiting, copying and finishing moves as running', () => {
    expect(['queued', 'copying', 'switched'].map((state) => isRunning(move({ state: state as HomeMoveSummary['state'] })))).toEqual([true, true, true])
    expect(['done', 'failed', 'cancelled'].map((state) => isRunning(move({ state: state as HomeMoveSummary['state'] })))).toEqual([false, false, false])
  })

  it('allows cancelling only before the switch', () => {
    expect(['queued', 'copying', 'switched', 'done'].map((state) => canCancel(move({ state: state as HomeMoveSummary['state'] })))).toEqual([true, true, false, false])
  })
})
