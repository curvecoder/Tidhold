import { describe, expect, it, vi } from 'vitest'
import { LazyPart } from './lazy.svelte'

describe('LazyPart', () => {
  it('load_WhenTheModuleArrives_KeepsItsDefaultExport', async () => {
    const part = new LazyPart(() => Promise.resolve({ default: 'screen' }))

    await part.load()

    expect(part.value).toBe('screen')
    expect(part.failed).toBe(false)
  })

  it('load_WhenCalledTwice_ImportsTheModuleOnce', async () => {
    const loader = vi.fn(() => Promise.resolve({ default: 'screen' }))
    const part = new LazyPart(loader)

    await Promise.all([part.load(), part.load()])
    await part.load()

    expect(loader).toHaveBeenCalledTimes(1)
  })

  it('load_WhenTheModuleCannotBeFetched_SaysItFailed', async () => {
    const warn = vi.spyOn(console, 'warn').mockImplementation(() => undefined)
    const part = new LazyPart<string>(() => Promise.reject(new TypeError('Failed to fetch dynamically imported module')))

    await part.load()

    expect(part.value).toBeNull()
    expect(part.failed).toBe(true)
    expect(warn).toHaveBeenCalledOnce()
    warn.mockRestore()
  })
})
