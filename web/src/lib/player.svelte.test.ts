import { describe, expect, it, vi } from 'vitest'
import type { FileEntry } from './contracts'
import { Player, folderTracks, formatTime, type PlayerAudio, type PlayerMediaSession, type TrackSource } from './player.svelte'

const types = { '.mp3': 'audio/mpeg', '.flac': 'audio/flac', '.jpg': 'image/jpeg', '.mp4': 'video/mp4' }

function entry(name: string, isFolder = false): FileEntry {
  return { name, isFolder, size: isFolder ? null : 1, modifiedAt: '2026-12-21T10:00:00Z' }
}

function track(name: string, share?: string): TrackSource {
  return { name, path: `Music/${name}`, album: 'Music', share }
}

class FakeAudio implements PlayerAudio {
  src = ''
  currentTime = 0
  duration = Number.NaN
  paused = true
  muted = false
  removed: string[] = []
  loads = 0
  refusal: Error | null = null
  readonly listeners = new Map<string, (() => void)[]>()

  play() {
    if (this.refusal !== null) {
      return Promise.reject(this.refusal)
    }

    this.paused = false
    this.emit('play')
    return Promise.resolve()
  }

  pause() {
    this.paused = true
    this.emit('pause')
  }

  load() {
    this.loads++
  }

  removeAttribute(name: string) {
    this.removed.push(name)
    if (name === 'src') {
      this.src = ''
    }
  }

  addEventListener(type: string, listener: () => void) {
    this.listeners.set(type, [...(this.listeners.get(type) ?? []), listener])
  }

  emit(type: string) {
    for (const listener of this.listeners.get(type) ?? []) {
      listener()
    }
  }
}

class FakeSession implements PlayerMediaSession {
  metadata: unknown = null
  playbackState: MediaSessionPlaybackState = 'none'
  readonly handlers = new Map<MediaSessionAction, MediaSessionActionHandler | null>()
  positions: MediaPositionState[] = []

  setActionHandler(action: MediaSessionAction, handler: MediaSessionActionHandler | null) {
    this.handlers.set(action, handler)
  }

  setPositionState(state?: MediaPositionState) {
    if (state !== undefined) {
      this.positions.push(state)
    }
  }

  run(action: MediaSessionAction, details: Partial<MediaSessionActionDetails> = {}) {
    this.handlers.get(action)?.({ action, ...details })
  }
}

function playerWithSession() {
  const audio = new FakeAudio()
  const mediaSession = new FakeSession()
  const player = new Player(audio, { mediaSession, createMetadata: (init) => ({ ...init }) })
  return { audio, mediaSession, player }
}

describe('folderTracks', () => {
  it('folderTracks_WhenTheFolderMixesFiles_KeepsOnlyTheAudioFilesInListOrder', () => {
    const entries = [entry('b.mp3'), entry('Live', true), entry('cover.jpg'), entry('a.flac'), entry('clip.mp4'), entry('notes.txt')]

    const tracks = folderTracks(entries, 'Music/Album', 'Album', types, 'share-1')

    expect(tracks).toEqual([
      { name: 'b.mp3', path: 'Music/Album/b.mp3', album: 'Album', share: 'share-1' },
      { name: 'a.flac', path: 'Music/Album/a.flac', album: 'Album', share: 'share-1' },
    ])
  })
})

describe('formatTime', () => {
  it.each([
    [0, '0:00'],
    [7.9, '0:07'],
    [65, '1:05'],
    [3725, '1:02:05'],
    [Number.NaN, '0:00'],
    [Number.POSITIVE_INFINITY, '0:00'],
  ])('formatTime_WhenGiven%s_Writes%s', (seconds, text) => {
    expect(formatTime(seconds)).toBe(text)
  })
})

describe('Player', () => {
  it('playFolder_WhenAStartIsChosen_QueuesTheFolderAndPlaysTheChosenTrack', () => {
    const audio = new FakeAudio()
    const player = new Player(audio)

    player.playFolder([track('a.mp3'), track('b.mp3', 'share-1'), track('c.mp3')], 1)

    expect(player.queue.map((item) => item.name)).toEqual(['a.mp3', 'b.mp3', 'c.mp3'])
    expect(player.current?.name).toBe('b.mp3')
    expect(player.open).toBe(true)
    expect(audio.src).toBe('/api/files/media?path=Music%2Fb.mp3&share=share-1')
    expect(player.playing).toBe(true)
  })

  it('play_WhenAFileIsChosen_ReplacesTheQueueWithIt', () => {
    const player = new Player(new FakeAudio())
    player.playFolder([track('a.mp3'), track('b.mp3')], 0)

    player.play(track('z.mp3'))

    expect(player.queue.map((item) => item.name)).toEqual(['z.mp3'])
    expect(player.current?.name).toBe('z.mp3')
  })

  it('next_WhenATrackFollows_PlaysIt', () => {
    const audio = new FakeAudio()
    const player = new Player(audio)
    player.playFolder([track('a.mp3'), track('b.mp3')], 0)

    player.next()

    expect(player.current?.name).toBe('b.mp3')
    expect(audio.src).toBe('/api/files/media?path=Music%2Fb.mp3')
  })

  it('previous_WhenATrackComesBefore_PlaysIt', () => {
    const player = new Player(new FakeAudio())
    player.playFolder([track('a.mp3'), track('b.mp3')], 1)

    player.previous()

    expect(player.current?.name).toBe('a.mp3')
  })

  it('previous_WhenOnTheFirstTrack_StartsItAgain', () => {
    const audio = new FakeAudio()
    const player = new Player(audio)
    player.playFolder([track('a.mp3'), track('b.mp3')], 0)
    audio.currentTime = 42

    player.previous()

    expect(player.current?.name).toBe('a.mp3')
    expect(audio.currentTime).toBe(0)
  })

  it('ended_WhenATrackFollows_PlaysTheNextOne', () => {
    const audio = new FakeAudio()
    const player = new Player(audio)
    player.playFolder([track('a.mp3'), track('b.mp3')], 0)

    audio.emit('ended')

    expect(player.current?.name).toBe('b.mp3')
    expect(player.playing).toBe(true)
  })

  it('ended_WhenTheLastTrackEnds_StopsPlayingAndKeepsTheBarOnTheLastTrack', () => {
    const audio = new FakeAudio()
    const player = new Player(audio)
    player.playFolder([track('a.mp3'), track('b.mp3')], 1)
    audio.currentTime = 180
    audio.paused = true

    audio.emit('pause')
    audio.emit('ended')

    expect(player.playing).toBe(false)
    expect(player.current?.name).toBe('b.mp3')
    expect(audio.currentTime).toBe(0)
  })

  it('enqueue_WhenNothingPlays_StartsTheTrack', () => {
    const audio = new FakeAudio()
    const player = new Player(audio)

    player.enqueue(track('a.mp3'))

    expect(player.current?.name).toBe('a.mp3')
    expect(player.playing).toBe(true)
  })

  it('enqueue_WhenATrackPlays_AddsTheNewOneAtTheEndWithoutInterrupting', () => {
    const audio = new FakeAudio()
    const player = new Player(audio)
    player.play(track('a.mp3'))

    player.enqueue(track('b.mp3'))

    expect(player.queue.map((item) => item.name)).toEqual(['a.mp3', 'b.mp3'])
    expect(player.current?.name).toBe('a.mp3')
    expect(audio.src).toBe('/api/files/media?path=Music%2Fa.mp3')
  })

  it('remove_WhenAnEarlierTrackIsRemoved_KeepsPlayingTheCurrentOne', () => {
    const player = new Player(new FakeAudio())
    player.playFolder([track('a.mp3'), track('b.mp3'), track('c.mp3')], 1)

    player.remove(player.queue[0].id)

    expect(player.queue.map((item) => item.name)).toEqual(['b.mp3', 'c.mp3'])
    expect(player.current?.name).toBe('b.mp3')
  })

  it('remove_WhenTheCurrentTrackIsRemoved_PlaysTheOneAfterIt', () => {
    const audio = new FakeAudio()
    const player = new Player(audio)
    player.playFolder([track('a.mp3'), track('b.mp3'), track('c.mp3')], 1)

    player.remove(player.queue[1].id)

    expect(player.current?.name).toBe('c.mp3')
    expect(audio.src).toBe('/api/files/media?path=Music%2Fc.mp3')
  })

  it('remove_WhenTheOnlyTrackIsRemoved_ClosesThePlayer', () => {
    const player = new Player(new FakeAudio())
    player.play(track('a.mp3'))

    player.remove(player.queue[0].id)

    expect(player.open).toBe(false)
  })

  it('clear_WhenTheQueueHoldsOtherTracks_KeepsOnlyTheCurrentOne', () => {
    const player = new Player(new FakeAudio())
    player.playFolder([track('a.mp3'), track('b.mp3'), track('c.mp3')], 1)

    player.clear()

    expect(player.queue.map((item) => item.name)).toEqual(['b.mp3'])
    expect(player.current?.name).toBe('b.mp3')
  })

  it('jumpTo_WhenATrackOfTheQueueIsChosen_PlaysIt', () => {
    const player = new Player(new FakeAudio())
    player.playFolder([track('a.mp3'), track('b.mp3'), track('c.mp3')], 0)

    player.jumpTo(player.queue[2].id)

    expect(player.current?.name).toBe('c.mp3')
  })

  it('toggle_WhenPlaying_PausesThenPlaysAgain', () => {
    const audio = new FakeAudio()
    const player = new Player(audio)
    player.play(track('a.mp3'))

    player.toggle()
    expect(player.playing).toBe(false)
    expect(audio.paused).toBe(true)

    player.toggle()
    expect(player.playing).toBe(true)
  })

  it('seek_WhenTheDurationIsKnown_MovesThePositionWithinTheTrack', () => {
    const audio = new FakeAudio()
    const player = new Player(audio)
    player.play(track('a.mp3'))
    audio.duration = 200
    audio.emit('durationchange')

    player.seek(500)

    expect(player.duration).toBe(200)
    expect(audio.currentTime).toBe(200)
    expect(player.position).toBe(200)
  })

  it('timeupdate_WhenTheAudioMoves_FollowsItsPosition', () => {
    const audio = new FakeAudio()
    const player = new Player(audio)
    player.play(track('a.mp3'))
    audio.currentTime = 12.5

    audio.emit('timeupdate')

    expect(player.position).toBe(12.5)
  })

  it('toggleMute_WhenCalled_MutesThenUnmutesTheAudio', () => {
    const audio = new FakeAudio()
    const player = new Player(audio)

    player.toggleMute()
    expect(audio.muted).toBe(true)
    expect(player.muted).toBe(true)

    player.toggleMute()
    expect(audio.muted).toBe(false)
  })

  it('error_WhenTheFileCannotBePlayed_MarksTheTrackFailed', () => {
    const audio = new FakeAudio()
    const player = new Player(audio)
    player.play(track('a.mp3'))

    audio.emit('error')

    expect(player.failed).toBe(true)
    expect(player.playing).toBe(false)
  })

  it('play_WhenTheBrowserRefusesToStart_ShowsThePlayerPaused', async () => {
    const audio = new FakeAudio()
    audio.refusal = new DOMException('Not allowed', 'NotAllowedError')
    const player = new Player(audio)

    player.play(track('a.mp3'))
    await Promise.resolve()
    await Promise.resolve()

    expect(player.open).toBe(true)
    expect(player.playing).toBe(false)
  })

  it('stop_WhenPlaying_EmptiesTheQueueAndReleasesTheFile', () => {
    const audio = new FakeAudio()
    const player = new Player(audio)
    player.playFolder([track('a.mp3'), track('b.mp3')], 0)

    player.stop()

    expect(player.open).toBe(false)
    expect(player.queue).toEqual([])
    expect(audio.paused).toBe(true)
    expect(audio.removed).toContain('src')
    expect(audio.loads).toBeGreaterThan(0)
  })

  it('stop_WhenAnotherAccountSignsInAfterwards_LeavesNothingOfTheFormerQueue', () => {
    const { audio, mediaSession, player } = playerWithSession()
    player.playFolder([track('a.mp3'), track('b.mp3')], 0)

    player.stop()
    player.enqueue(track('mine.mp3'))

    expect(player.queue.map((item) => item.name)).toEqual(['mine.mp3'])
    expect(audio.src).toBe('/api/files/media?path=Music%2Fmine.mp3')
    expect(mediaSession.metadata).toMatchObject({ title: 'mine.mp3' })
  })

  it('constructor_WhenTheMediaSessionExists_RegistersTheLockScreenActions', () => {
    const { mediaSession } = playerWithSession()

    expect([...mediaSession.handlers.keys()].sort()).toEqual(['nexttrack', 'pause', 'play', 'previoustrack', 'seekto', 'stop'])
  })

  it('mediaSession_WhenATrackStarts_DescribesItWithTheFolderAsAlbum', () => {
    const { mediaSession, player } = playerWithSession()

    player.play(track('a.mp3'))

    expect(mediaSession.metadata).toMatchObject({ title: 'a.mp3', album: 'Music' })
    expect((mediaSession.metadata as MediaMetadataInit).artwork?.length).toBeGreaterThan(0)
    expect(mediaSession.playbackState).toBe('playing')
  })

  it('mediaSession_WhenTheLockScreenActsOnThePlayer_PlaysPausesSkipsSeeksAndStops', () => {
    const { audio, mediaSession, player } = playerWithSession()
    player.playFolder([track('a.mp3'), track('b.mp3')], 0)
    audio.duration = 300
    audio.emit('durationchange')

    mediaSession.run('pause')
    expect(player.playing).toBe(false)
    expect(mediaSession.playbackState).toBe('paused')
    mediaSession.run('play')
    expect(player.playing).toBe(true)
    mediaSession.run('nexttrack')
    expect(player.current?.name).toBe('b.mp3')
    mediaSession.run('previoustrack')
    expect(player.current?.name).toBe('a.mp3')
    mediaSession.run('seekto', { seekTime: 30 })
    expect(audio.currentTime).toBe(30)
    mediaSession.run('stop')
    expect(player.open).toBe(false)
    expect(mediaSession.metadata).toBeNull()
    expect(mediaSession.playbackState).toBe('none')
  })

  it('constructor_WhenTheBrowserLacksAnAction_RegistersTheOthers', () => {
    const audio = new FakeAudio()
    const mediaSession = new FakeSession()
    const register = vi.spyOn(mediaSession, 'setActionHandler')
    register.mockImplementation((action, handler) => {
      if (action === 'stop') {
        throw new TypeError('The action stop is not supported.')
      }

      mediaSession.handlers.set(action, handler)
    })

    const create = () => new Player(audio, { mediaSession, createMetadata: (init) => init })

    expect(create).not.toThrow()
    expect(mediaSession.handlers.has('nexttrack')).toBe(true)
  })
})
