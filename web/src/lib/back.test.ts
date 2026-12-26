import { describe, expect, it, vi } from 'vitest'
import { closeOnBack } from './back'

/** A browser history reduced to what the viewers use: Back is announced by a popstate event. */
class FakeHistory extends EventTarget {
  entries: unknown[] = [null]

  get state(): unknown {
    return this.entries.at(-1)
  }

  pushState(state: unknown) {
    this.entries.push(state)
  }

  back() {
    this.entries.pop()
    this.dispatchEvent(new Event('popstate'))
  }
}

describe('closeOnBack', () => {
  it('closes the viewer when the user goes back', () => {
    const history = new FakeHistory()
    const close = vi.fn()
    closeOnBack(close, history, history)

    history.back()

    expect(close).toHaveBeenCalledOnce()
    expect(history.entries).toEqual([null])
  })

  it('removes its own step when the viewer closes another way', () => {
    const history = new FakeHistory()
    const close = vi.fn()
    const release = closeOnBack(close, history, history)

    release()

    expect(close).not.toHaveBeenCalled()
    expect(history.entries).toEqual([null])
  })

  it('does not go back twice once the user went back', () => {
    const history = new FakeHistory()
    history.pushState('files')
    const release = closeOnBack(vi.fn(), history, history)
    history.back()

    release()

    expect(history.entries).toEqual([null, 'files'])
  })

  it('stays on the new page when the viewer closes because the user went elsewhere', () => {
    const history = new FakeHistory()
    const release = closeOnBack(vi.fn(), history, history)
    history.pushState('elsewhere')

    release()

    expect(history.state).toBe('elsewhere')
  })
})
