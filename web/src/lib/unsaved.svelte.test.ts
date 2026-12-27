import { describe, expect, it, vi } from 'vitest'
import { UnsavedWork } from './unsaved.svelte'

describe('UnsavedWork', () => {
  it('leave_WhenNothingIsUnsaved_RunsTheActionAtOnce', () => {
    const work = new UnsavedWork()
    const action = vi.fn()
    work.watch(() => false)

    work.leave(action)

    expect(action).toHaveBeenCalledOnce()
    expect(work.questions.current).toBeNull()
  })

  it('leave_WhenTextIsUnsaved_RunsTheActionOnlyOnceTheUserAgrees', async () => {
    const work = new UnsavedWork()
    const action = vi.fn()
    work.watch(() => true)

    work.leave(action)
    expect(action).not.toHaveBeenCalled()
    await work.questions.answer()

    expect(action).toHaveBeenCalledOnce()
    expect(work.any).toBe(false)
  })

  it('watch_WhenAnotherEditorTookItsPlace_KeepsTheNewOne', () => {
    const work = new UnsavedWork()
    const forget = work.watch(() => false)
    work.watch(() => true)

    forget()

    expect(work.any).toBe(true)
  })
})
