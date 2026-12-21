import type { FileEntry } from './contracts'
import { joinPath } from './files'
import { mediaKind, mediaUrl } from './media'

/** A song to play: its name, its path in the space it lives in, and the folder it comes from, shown as the album. */
export interface TrackSource {
  name: string
  path: string
  album: string
  share?: string
}

/** A song of the queue. The same file can be queued twice, so the queue tells them apart by id. */
export interface Track extends TrackSource {
  id: number
}

/** What the player needs from an audio element. */
export interface PlayerAudio {
  src: string
  currentTime: number
  readonly duration: number
  readonly paused: boolean
  muted: boolean
  play(): Promise<void>
  pause(): void
  load(): void
  removeAttribute(name: string): void
  addEventListener(type: string, listener: () => void): void
}

/** What the player needs from the Media Session API, which puts the controls on a phone's lock screen and on headphones. */
export interface PlayerMediaSession {
  metadata: unknown
  playbackState: MediaSessionPlaybackState
  setActionHandler(action: MediaSessionAction, handler: MediaSessionActionHandler | null): void
  setPositionState?(state?: MediaPositionState): void
}

/** Builds the description of a song for the lock screen: <c>new MediaMetadata(init)</c> in a browser. */
export type MetadataFactory = (init: MediaMetadataInit) => unknown

// The icons of the installed application, shown as the cover of every song on the lock screen.
const artwork: MediaImage[] = [
  { src: '/icons/icon-192.png', sizes: '192x192', type: 'image/png' },
  { src: '/icons/icon-512.png', sizes: '512x512', type: 'image/png' },
]

const secondsPerMinute = 60
const secondsPerHour = 3600

/** The songs of a folder, in the order of its listing. Folders, photos, videos and other files are left out. */
export function folderTracks(entries: readonly FileEntry[], folder: string, album: string, types: Readonly<Record<string, string>>, share?: string): TrackSource[] {
  return entries
    .filter((entry) => !entry.isFolder && mediaKind(entry.name, types) === 'audio')
    .map((entry) => ({ name: entry.name, path: joinPath(folder, entry.name), album, ...(share === undefined ? {} : { share }) }))
}

/** A time in the song as players write it: 1:05, or 1:02:05 past an hour. An unknown length reads 0:00. */
export function formatTime(seconds: number): string {
  const whole = Number.isFinite(seconds) && seconds > 0 ? Math.floor(seconds) : 0
  const hours = Math.floor(whole / secondsPerHour)
  const minutes = Math.floor((whole % secondsPerHour) / secondsPerMinute)
  const rest = String(whole % secondsPerMinute).padStart(2, '0')
  return hours > 0 ? `${hours}:${String(minutes).padStart(2, '0')}:${rest}` : `${minutes}:${rest}`
}

/**
 * The music of the session, kept by the application rather than a screen, so it goes on while the user moves between pages.
 * One audio element plays the songs of the queue one after another. The phone's lock screen and headphones drive it
 * through the Media Session API when the browser has it.
 */
export class Player {
  queue = $state<Track[]>([])
  index = $state(-1)
  playing = $state(false)
  position = $state(0)
  duration = $state(0)
  muted = $state(false)
  failed = $state(false)

  #nextId = 0

  constructor(
    private readonly audio: PlayerAudio,
    private readonly session?: { mediaSession: PlayerMediaSession; createMetadata: MetadataFactory },
  ) {
    audio.addEventListener('play', () => this.#playingChanged(true))
    audio.addEventListener('pause', () => this.#playingChanged(false))
    audio.addEventListener('timeupdate', () => (this.position = audio.currentTime))
    audio.addEventListener('durationchange', () => {
      this.duration = Number.isFinite(audio.duration) ? audio.duration : 0
      this.#sharePosition()
    })
    audio.addEventListener('ended', () => this.#ended())
    audio.addEventListener('error', () => {
      if (this.open) {
        this.failed = true
        this.playing = false
      }
    })
    this.#registerActions()
  }

  get current(): Track | undefined {
    return this.queue[this.index]
  }

  /** True while the bar shows a song, playing or paused. */
  get open(): boolean {
    return this.current !== undefined
  }

  get hasNext(): boolean {
    return this.index < this.queue.length - 1
  }

  /** Puts the songs of a folder in the queue, in their order, and plays the one the user chose. */
  playFolder(tracks: readonly TrackSource[], start: number) {
    this.queue = tracks.map((track) => this.#queued(track))
    this.#load(Math.min(Math.max(start, 0), this.queue.length - 1))
  }

  /** Plays one song alone, in place of the queue. */
  play(track: TrackSource) {
    this.playFolder([track], 0)
  }

  /** Adds a song at the end of the queue. With nothing playing, it starts at once. */
  enqueue(track: TrackSource) {
    this.queue.push(this.#queued(track))
    if (!this.open) {
      this.#load(this.queue.length - 1)
    }
  }

  jumpTo(id: number) {
    const position = this.queue.findIndex((track) => track.id === id)
    if (position >= 0) {
      this.#load(position)
    }
  }

  next() {
    if (this.hasNext) {
      this.#load(this.index + 1)
    }
  }

  /** The song before. On the first one, the same song from its start. */
  previous() {
    if (this.index > 0) {
      this.#load(this.index - 1)
    } else {
      this.seek(0)
    }
  }

  toggle() {
    if (this.playing) {
      this.pause()
    } else {
      this.resume()
    }
  }

  pause() {
    this.audio.pause()
  }

  resume() {
    if (this.open) {
      this.#start()
    }
  }

  seek(seconds: number) {
    const limit = this.duration > 0 ? this.duration : Number.POSITIVE_INFINITY
    const target = Math.min(Math.max(seconds, 0), limit)
    this.audio.currentTime = target
    this.position = target
    this.#sharePosition()
  }

  toggleMute() {
    this.muted = !this.muted
    this.audio.muted = this.muted
  }

  /** Takes a song out of the queue. When it is the one playing, the next one starts, and the player closes after the last. */
  remove(id: number) {
    const position = this.queue.findIndex((track) => track.id === id)
    if (position < 0) {
      return
    }

    if (position !== this.index) {
      this.queue.splice(position, 1)
      if (position < this.index) {
        this.index--
      }

      return
    }

    if (this.queue.length === 1) {
      this.stop()
      return
    }

    this.queue.splice(position, 1)
    this.#load(Math.min(position, this.queue.length - 1))
  }

  /** Keeps only the song playing. */
  clear() {
    const current = this.current
    if (current !== undefined) {
      this.queue = [current]
      this.index = 0
    }
  }

  /**
   * Stops the music, empties the queue and lets go of the file, so that nothing of it stays for the next person who signs
   * in on the same browser.
   */
  stop() {
    this.audio.pause()
    this.audio.removeAttribute('src')
    this.audio.load()
    this.queue = []
    this.index = -1
    this.playing = false
    this.position = 0
    this.duration = 0
    this.failed = false
    if (this.session !== undefined) {
      this.session.mediaSession.metadata = null
      this.session.mediaSession.playbackState = 'none'
    }
  }

  #queued(track: TrackSource): Track {
    return { ...track, id: this.#nextId++ }
  }

  #load(position: number) {
    this.index = position
    const track = this.queue[position]
    this.failed = false
    this.position = 0
    this.duration = 0
    this.audio.src = mediaUrl(track.path, track.share)
    if (this.session !== undefined) {
      this.session.mediaSession.metadata = this.session.createMetadata({ title: track.name, album: track.album, artwork })
    }

    this.#start()
  }

  #start() {
    this.audio.play().catch((error: unknown) => {
      if (error instanceof DOMException && error.name === 'AbortError') {
        // Another song replaced this one before it started. Its own play call decides what the bar shows.
        return
      }

      // The browser refused to start without a gesture, or cannot read the file. The bar stays, paused, and the user
      // presses play again or moves to another song.
      console.warn('The song could not start.', error)
      this.playing = false
    })
  }

  #playingChanged(playing: boolean) {
    if (!this.open) {
      return
    }

    this.playing = playing
    if (this.session !== undefined) {
      this.session.mediaSession.playbackState = playing ? 'playing' : 'paused'
    }
  }

  #ended() {
    if (this.hasNext) {
      this.#load(this.index + 1)
      return
    }

    // The queue is over: the last song stays in the bar, back at its start, ready to be played again.
    this.playing = false
    this.seek(0)
  }

  #sharePosition() {
    const mediaSession = this.session?.mediaSession
    if (mediaSession?.setPositionState === undefined || this.duration <= 0) {
      return
    }

    mediaSession.setPositionState({ duration: this.duration, position: Math.min(this.position, this.duration), playbackRate: 1 })
  }

  #registerActions() {
    const mediaSession = this.session?.mediaSession
    if (mediaSession === undefined) {
      return
    }

    const actions: [MediaSessionAction, MediaSessionActionHandler][] = [
      ['play', () => this.resume()],
      ['pause', () => this.pause()],
      ['previoustrack', () => this.previous()],
      ['nexttrack', () => this.next()],
      ['stop', () => this.stop()],
      ['seekto', (details) => this.seek(details.seekTime ?? this.position)],
    ]
    for (const [action, handler] of actions) {
      try {
        mediaSession.setActionHandler(action, handler)
      } catch (error) {
        if (!(error instanceof TypeError)) {
          throw error
        }

        // Some browsers know only part of the actions and throw for the others. The lock screen then offers the rest.
        console.info(`The browser has no lock screen action ${action}.`)
      }
    }
  }
}
