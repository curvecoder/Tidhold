import { describe, expect, it } from 'vitest'
import { ApiError } from './api'
import { Task } from './task.svelte'

describe('Task', () => {
  it('run_WhenTheWorkSucceeds_ClearsTheErrorAndReturnsTrue', async () => {
    const task = new Task()
    task.error = 'old'

    const succeeded = await task.run(async () => {})

    expect(succeeded).toBe(true)
    expect(task.error).toBe('')
    expect(task.busy).toBe(false)
  })

  it('run_WhenTheWorkFails_KeepsTheMessageAndReturnsFalse', async () => {
    const task = new Task()

    const succeeded = await task.run(() => Promise.reject(new ApiError(409, { detail: 'Already taken.' })))

    expect(succeeded).toBe(false)
    expect(task.error).toBe('Already taken.')
    expect(task.busy).toBe(false)
  })

  it('run_WhileTheWorkRuns_IsBusy', async () => {
    const task = new Task()
    let busyDuringWork = false

    await task.run(async () => {
      busyDuringWork = task.busy
    })

    expect(busyDuringWork).toBe(true)
  })
})
