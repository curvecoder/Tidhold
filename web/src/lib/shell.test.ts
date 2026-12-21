import { describe, expect, it, vi } from 'vitest'
import { clearOwnCaches, registerShellWorker } from './shell'

describe('registerShellWorker', () => {
  it('registerShellWorker_WhenBuiltForRelease_RegistersTheWorkerAtTheRoot', async () => {
    const register = vi.fn().mockResolvedValue({})

    const registered = await registerShellWorker({ serviceWorker: { register } }, false)

    expect(registered).toBe(true)
    expect(register).toHaveBeenCalledWith('/sw.js', { scope: '/', updateViaCache: 'none' })
  })

  it('registerShellWorker_WhenRunByTheDevelopmentServer_RegistersNothing', async () => {
    const register = vi.fn().mockResolvedValue({})

    const registered = await registerShellWorker({ serviceWorker: { register } }, true)

    expect(registered).toBe(false)
    expect(register).not.toHaveBeenCalled()
  })

  it('registerShellWorker_WhenTheBrowserHasNoWorkers_RegistersNothing', async () => {
    expect(await registerShellWorker({}, false)).toBe(false)
  })

  it('registerShellWorker_WhenTheRegistrationFails_KeepsTheAppRunning', async () => {
    const warn = vi.spyOn(console, 'warn').mockImplementation(() => undefined)
    const register = vi.fn().mockRejectedValue(new DOMException('Blocked', 'SecurityError'))

    const registered = await registerShellWorker({ serviceWorker: { register } }, false)

    expect(registered).toBe(false)
    expect(warn).toHaveBeenCalledOnce()
    warn.mockRestore()
  })
})

describe('clearOwnCaches', () => {
  it('clearOwnCaches_WhenSomeoneSignsOut_DeletesEveryCacheOfTheOrigin', async () => {
    const deleted: string[] = []
    const storage = {
      keys: async () => ['tidhold-shell-a', 'tidhold-shell-b'],
      delete: async (name: string) => {
        deleted.push(name)
        return true
      },
    }

    await clearOwnCaches(storage)

    expect(deleted).toEqual(['tidhold-shell-a', 'tidhold-shell-b'])
  })

  it('clearOwnCaches_WhenThePageIsNotSecure_DoesNothing', async () => {
    await expect(clearOwnCaches(undefined)).resolves.toBeUndefined()
  })
})
