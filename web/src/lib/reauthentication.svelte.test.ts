import { describe, expect, it, vi } from 'vitest'
import { ApiError } from './api'
import { Reauthentication } from './reauthentication.svelte'
import { reauthenticationRequired } from './settings'
import { Task } from './task.svelte'

describe('Reauthentication', () => {
  it('run_WhenTheServerWantsThePasswordAgain_KeepsTheChangeAndSendsItOnceConfirmed', async () => {
    const task = new Task()
    const change = new Reauthentication(task)
    const work = vi.fn<() => Promise<void>>().mockRejectedValueOnce(new ApiError(403, { type: reauthenticationRequired }))

    const done = await change.run(work)
    const asked = change.waiting
    await change.confirmed()

    expect(done).toBe(false)
    expect(asked).toBe(true)
    expect(work).toHaveBeenCalledTimes(2)
    expect(change.waiting).toBe(false)
    expect(task.error).toBe('')
  })

  it('run_WhenTheChangeFailsOtherwise_AsksForNothing', async () => {
    const task = new Task()
    const change = new Reauthentication(task)

    const done = await change.run(() => Promise.reject(new ApiError(409, { title: 'No.' })))

    expect(done).toBe(false)
    expect(change.waiting).toBe(false)
    expect(task.error).not.toBe('')
  })
})
