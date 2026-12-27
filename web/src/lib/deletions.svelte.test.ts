import { describe, expect, it, vi } from 'vitest'
import { Deletions } from './deletions.svelte'

/** A deletion that ends when the test says so. */
function held() {
  let succeed: () => void = () => {}
  let refuse: (reason: Error) => void = () => {}
  const work = new Promise<void>((resolve, reject) => {
    succeed = resolve
    refuse = reject
  })
  return { work: () => work, succeed: () => succeed(), refuse: (message: string) => refuse(new Error(message)) }
}

describe('Deletions', () => {
  it('run_WhileTheDeletionRuns_TellsWhatIsDeleted', async () => {
    const deletions = new Deletions()
    const deletion = held()

    const running = deletions.run('1', 'Photos', deletion.work)

    expect(deletions.has('1')).toBe(true)
    expect(deletions.has('2')).toBe(false)
    expect(deletions.names).toEqual(['Photos'])
    deletion.succeed()
    expect(await running).toBe(true)
    expect(deletions.names).toEqual([])
  })

  it('run_WhenTheSameDeletionRunsAlready_DoesNotStartItAgain', async () => {
    const deletions = new Deletions()
    const deletion = held()
    const repeated = vi.fn(async () => {})
    const running = deletions.run('1', 'Photos', deletion.work)

    const second = await deletions.run('1', 'Photos', repeated)

    expect(second).toBe(false)
    expect(repeated).not.toHaveBeenCalled()
    expect(deletions.has('1')).toBe(true)
    deletion.succeed()
    await running
  })

  it('run_WhenTheDeletionIsRefused_KeepsTheMessageUntilItIsTriedAgain', async () => {
    const deletions = new Deletions()

    const succeeded = await deletions.run('1', 'Photos', () => Promise.reject(new Error('A file is open.')))

    expect(succeeded).toBe(false)
    expect(deletions.has('1')).toBe(false)
    await deletions.run('2', 'Music', () => Promise.reject(new Error('The disk is gone.')))
    await deletions.run('3', 'Films', async () => {})
    expect(deletions.errors).toEqual(['Photos: A file is open.', 'Music: The disk is gone.'])
    await deletions.run('1', 'Photos', async () => {})
    expect(deletions.errors).toEqual(['Music: The disk is gone.'])
  })

  it('run_WhenTheListIsReadAgain_HoldsTheEntryUntilThen', async () => {
    const deletions = new Deletions()
    const reading = held()
    deletions.onEnd = reading.work

    const running = deletions.run('1', 'Photos', async () => {})
    await Promise.resolve()

    expect(deletions.has('1')).toBe(true)
    reading.succeed()
    await running
    expect(deletions.has('1')).toBe(false)
  })

  it('reset_WhileADeletionRuns_TellsNothingOfItToTheNextUser', async () => {
    const deletions = new Deletions()
    const deletion = held()
    const running = deletions.run('1', 'Photos', deletion.work)
    deletions.onEnd = vi.fn(async () => {})

    deletions.reset()
    deletion.refuse('A file is open.')
    await running

    expect(deletions.has('1')).toBe(false)
    expect(deletions.errors).toEqual([])
    expect(deletions.onEnd).not.toHaveBeenCalled()
  })
})
