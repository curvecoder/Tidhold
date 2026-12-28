import { describe, expect, it, vi } from 'vitest'
import { PresenceHeartbeat, type HeartbeatApi, type PageVisibility } from './presence'

class FakeVisibility implements PageVisibility {
  visible = true
  listener: (() => void) | undefined

  isVisible() {
    return this.visible
  }

  onChange(listener: () => void) {
    this.listener = listener
    return () => (this.listener = undefined)
  }
}

function scripted(intervalSeconds = 60) {
  const posted: string[] = []
  const waits: number[] = []
  const api: HeartbeatApi = {
    post: vi.fn((path: string) => {
      posted.push(path)
      return Promise.resolve({ intervalSeconds })
    }) as HeartbeatApi['post'],
  }
  return { api, posted, waits }
}

describe('PresenceHeartbeat', () => {
  it('start_WhenThePageIsVisible_SendsASignOfLifeThenWaitsTheIntervalTheServerGave', async () => {
    const { api, posted, waits } = scripted(45)
    const visibility = new FakeVisibility()
    const heartbeat = new PresenceHeartbeat(api, visibility, (milliseconds) => {
      waits.push(milliseconds)
      return new Promise<void>((done) => setTimeout(done, 0))
    })

    heartbeat.start()
    await vi.waitFor(() => expect(posted.length).toBeGreaterThanOrEqual(2))
    heartbeat.stop()

    expect(posted[0]).toBe('/api/chat/heartbeat')
    expect(waits[0]).toBe(45_000)
  })

  it('start_WhenThePageIsHidden_SendsNothingUntilItIsShownAgain', async () => {
    const { api, posted } = scripted()
    const visibility = new FakeVisibility()
    visibility.visible = false
    const heartbeat = new PresenceHeartbeat(api, visibility, () => new Promise<void>(() => undefined))

    heartbeat.start()
    await Promise.resolve()
    const whileHidden = posted.length
    visibility.visible = true
    visibility.listener?.()
    await vi.waitFor(() => expect(posted).toHaveLength(1))

    expect(whileHidden).toBe(0)
    heartbeat.stop()
  })

  it('beat_WhenOneSignOfLifeIsLost_SendsTheNextOne', async () => {
    const { api, posted } = scripted()
    vi.mocked(api.post).mockRejectedValueOnce(new Error('offline'))
    const waits: number[] = []
    const heartbeat = new PresenceHeartbeat(api, new FakeVisibility(), (milliseconds) => {
      waits.push(milliseconds)
      return new Promise<void>((done) => setTimeout(done, 0))
    })

    heartbeat.start()
    await vi.waitFor(() => expect(posted.length).toBeGreaterThanOrEqual(1))
    heartbeat.stop()

    expect(waits[0]).toBe(60_000)
  })

  it('stop_WhenCalled_SendsNoMoreSignsOfLifeAndForgetsThePage', async () => {
    const { api, posted } = scripted()
    const visibility = new FakeVisibility()
    let resume = () => undefined as void
    const heartbeat = new PresenceHeartbeat(api, visibility, () => new Promise<void>((done) => (resume = done)))
    heartbeat.start()
    await vi.waitFor(() => expect(posted).toHaveLength(1))

    heartbeat.stop()
    resume()
    await Promise.resolve()
    await Promise.resolve()

    expect(posted).toHaveLength(1)
    expect(visibility.listener).toBeUndefined()
  })
})
