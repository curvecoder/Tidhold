import { describe, expect, it, vi } from 'vitest'
import { formatDateTime, onSubmit } from './forms'

describe('onSubmit', () => {
  it('onSubmit_WhenTheFormIsSent_PreventsTheNavigationAndRunsTheHandler', () => {
    const handler = vi.fn().mockResolvedValue(undefined)
    const event = { preventDefault: vi.fn() } as unknown as SubmitEvent

    onSubmit(handler)(event)

    expect(event.preventDefault).toHaveBeenCalled()
    expect(handler).toHaveBeenCalled()
  })
})

describe('formatDateTime', () => {
  it('formatDateTime_WhenGivenAnIsoDate_FormatsItForTheReader', () => {
    expect(formatDateTime('2026-12-19T10:30:00Z', 'en-GB', 'UTC')).toBe('19 Dec 2026, 10:30')
  })
})
