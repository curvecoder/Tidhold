import { describe, expect, it } from 'vitest'
import { PendingQuestion } from './questions.svelte'

const question = (run: () => Promise<void> | void) => ({ title: 'Delete it?', message: 'It goes to the trash.', confirmLabel: 'Delete', danger: true, run })

describe('PendingQuestion', () => {
  it('ask_WhenNothingIsAsked_HoldsTheQuestion', () => {
    const pending = new PendingQuestion()

    pending.ask(question(() => {}))

    expect(pending.current?.title).toBe('Delete it?')
  })

  it('cancel_WhenAQuestionIsOpen_DropsItWithoutRunningTheAction', () => {
    const pending = new PendingQuestion()
    let ran = false
    pending.ask(question(() => {
      ran = true
    }))

    pending.cancel()

    expect(pending.current).toBeNull()
    expect(ran).toBe(false)
  })

  it('answer_WhenAQuestionIsOpen_ClosesItThenRunsTheAction', async () => {
    const pending = new PendingQuestion()
    let openWhileRunning: unknown = 'not run'
    pending.ask(question(() => {
      openWhileRunning = pending.current
    }))

    await pending.answer()

    expect(openWhileRunning).toBeNull()
    expect(pending.current).toBeNull()
  })

  it('answer_WhenNothingIsAsked_DoesNothing', async () => {
    const pending = new PendingQuestion()

    await expect(pending.answer()).resolves.toBeUndefined()
  })
})
