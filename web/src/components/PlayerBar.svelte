<script lang="ts">
  import { t, tn } from '../lib/i18n.svelte'
  import { formatTime, type Player } from '../lib/player.svelte'
  import ListMusic from '@lucide/svelte/icons/list-music'
  import ListX from '@lucide/svelte/icons/list-x'
  import Pause from '@lucide/svelte/icons/pause'
  import Play from '@lucide/svelte/icons/play'
  import SkipBack from '@lucide/svelte/icons/skip-back'
  import SkipForward from '@lucide/svelte/icons/skip-forward'
  import Square from '@lucide/svelte/icons/square'
  import Volume2 from '@lucide/svelte/icons/volume-2'
  import VolumeX from '@lucide/svelte/icons/volume-x'
  import X from '@lucide/svelte/icons/x'

  let { player }: { player: Player } = $props()

  const track = $derived(player.current)
  const glyph = { size: 18, strokeWidth: 1.75, 'aria-hidden': true } as const
  let showQueue = $state(false)

  // The bar outlives the music: the next song played after a stop opens it with the queue closed.
  $effect(() => {
    if (track === undefined) {
      showQueue = false
    }
  })

  function seek(event: Event) {
    player.seek(Number((event.currentTarget as HTMLInputElement).value))
  }

  // Escape closes the queue wherever the focus is, as it closes the other panels that float over the page.
  function onKey(event: KeyboardEvent) {
    if (event.key === 'Escape' && showQueue) {
      showQueue = false
    }
  }
</script>

<svelte:window onkeydown={onKey} />

{#if track !== undefined}
  <!-- Takes the height of the bar at the end of the page, so the bar never covers the last lines of a screen. -->
  <div class="spacer" aria-hidden="true"></div>
  <section class="player" aria-label={t('player.label')}>
    {#if showQueue}
      <div class="queue" id="player-queue" role="region" aria-label={t('player.queue')}>
        <div class="queue-head">
          <h3>{t('player.queue')} <span class="figure">{tn('player.queue-count', player.queue.length)}</span></h3>
          {#if player.queue.length > 1}
            <button type="button" class="secondary" onclick={() => player.clear()}><ListX size={16} strokeWidth={1.75} aria-hidden="true" />{t('player.queue-clear')}</button>
          {/if}
        </div>
        <ol>
          {#each player.queue as item, position (item.id)}
            <li aria-current={position === player.index ? 'true' : undefined}>
              <button type="button" class="pick" onclick={() => player.jumpTo(item.id)} aria-label={t('player.queue-play', { name: item.name })}>
                <span class="name">{item.name}</span>
                <span class="album">{item.album}</span>
              </button>
              <button type="button" class="icon" onclick={() => player.remove(item.id)} aria-label={t('player.queue-remove', { name: item.name })} title={t('player.queue-remove', { name: item.name })}><X size={16} strokeWidth={1.75} aria-hidden="true" /></button>
            </li>
          {/each}
        </ol>
      </div>
    {/if}

    <div class="bar">
      <div class="controls">
        <button type="button" class="icon" onclick={() => player.previous()} aria-label={t('player.previous')} title={t('player.previous')}><SkipBack {...glyph} /></button>
        <button type="button" class="play" onclick={() => player.toggle()} aria-label={player.playing ? t('player.pause') : t('player.play')} title={player.playing ? t('player.pause') : t('player.play')}>
          {#if player.playing}<Pause {...glyph} />{:else}<Play {...glyph} />{/if}
        </button>
        <button type="button" class="icon" onclick={() => player.next()} disabled={!player.hasNext} aria-label={t('player.next')} title={t('player.next')}><SkipForward {...glyph} /></button>
      </div>

      <p class="track">
        <span class="name" title={track.name}>{track.name}</span>
        <span class="album">
          {#if player.failed}
            <span class="error">{t('player.failed')}</span>
          {:else}
            {track.album}{#if player.queue.length > 1}{` · ${t('player.position', { index: player.index + 1, count: player.queue.length })}`}{/if}
          {/if}
        </span>
      </p>

      <div class="seek">
        <span class="figure">{formatTime(player.position)}</span>
        <input
          type="range"
          min="0"
          max={Math.max(player.duration, 0)}
          step="1"
          value={player.position}
          disabled={player.duration <= 0}
          oninput={seek}
          aria-label={t('player.seek')}
          aria-valuetext={t('player.seek-value', { position: formatTime(player.position), duration: formatTime(player.duration) })}
        />
        <span class="figure">{formatTime(player.duration)}</span>
      </div>

      <div class="extras">
        <button type="button" class="icon" onclick={() => player.toggleMute()} aria-pressed={player.muted} aria-label={t('player.mute')} title={t('player.mute')}>
          {#if player.muted}<VolumeX {...glyph} />{:else}<Volume2 {...glyph} />{/if}
        </button>
        <button type="button" class="icon" onclick={() => (showQueue = !showQueue)} aria-expanded={showQueue} aria-controls="player-queue" aria-label={t('player.queue')} title={t('player.queue')}><ListMusic {...glyph} /></button>
        <button type="button" class="icon" onclick={() => player.stop()} aria-label={t('player.stop')} title={t('player.stop')}><Square {...glyph} /></button>
      </div>
    </div>
  </section>
{/if}

<style>
  .spacer {
    height: 72px;
  }

  /* Beside the side bar, so the storage gauge at its foot stays in sight. On a phone the side bar is a drawer: width 0. */
  .player {
    position: fixed;
    right: 0;
    bottom: 0;
    left: var(--side-width, 0px);
    z-index: 40;
    background: var(--surface);
    border-top: 1px solid var(--border-strong);
    box-shadow: 0 -4px 16px rgb(0 0 0 / 6%);
  }

  .bar {
    display: grid;
    grid-template-columns: auto minmax(8rem, 1fr) minmax(12rem, 2fr) auto;
    grid-template-areas: 'controls track seek extras';
    align-items: center;
    gap: 8px 16px;
    max-width: 1120px;
    box-sizing: border-box;
    margin: 0 auto;
    padding: 10px 24px calc(10px + env(safe-area-inset-bottom));
  }

  .controls,
  .extras,
  .seek {
    display: flex;
    align-items: center;
    gap: 4px;
  }

  .controls {
    grid-area: controls;
  }

  .extras {
    grid-area: extras;
  }

  .seek {
    grid-area: seek;
    gap: 8px;
  }

  .play {
    min-width: 40px;
    min-height: 40px;
    padding: 0;
    border-radius: 20px;
  }

  .track {
    grid-area: track;
    display: grid;
    min-width: 0;
    margin: 0;
    line-height: 1.3;
  }

  .name {
    overflow: hidden;
    font-size: 14px;
    font-weight: 500;
    white-space: nowrap;
    text-overflow: ellipsis;
  }

  .album {
    overflow: hidden;
    color: var(--muted);
    font-size: 13px;
    white-space: nowrap;
    text-overflow: ellipsis;
  }

  .album .error {
    margin: 0;
  }

  input[type='range'] {
    flex: 1;
    min-width: 0;
    min-height: 24px;
    padding: 0;
    border: none;
    background: transparent;
    accent-color: var(--accent);
  }

  .queue {
    max-width: 1120px;
    max-height: min(50vh, 360px);
    overflow-y: auto;
    box-sizing: border-box;
    margin: 0 auto;
    padding: 12px 24px 0;
    border-bottom: 1px solid var(--border);
  }

  .queue-head {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    justify-content: space-between;
    gap: 8px;
    margin-bottom: 8px;
  }

  .queue-head h3 {
    margin: 0;
    font-size: 15px;
  }

  ol {
    margin: 0 0 12px;
    padding: 0;
    list-style: none;
  }

  li {
    display: flex;
    align-items: center;
    gap: 4px;
    border-radius: var(--radius-control);
  }

  li[aria-current='true'] {
    background: var(--accent-soft);
  }

  li[aria-current='true'] .pick .name {
    color: var(--accent);
  }

  /* A grid, so the name sits above its folder. The global button rules centre their content and space it apart. */
  .pick {
    display: grid;
    flex: 1;
    justify-content: stretch;
    justify-items: start;
    gap: 0;
    min-width: 0;
    padding: 6px 8px;
    border-color: transparent;
    background: transparent;
    color: var(--text);
    text-align: left;
  }

  .pick:hover:not(:disabled) {
    background: var(--sunken);
  }

  .pick .name,
  .pick .album {
    max-width: 100%;
  }

  /* A phone: the song and the buttons on the first line, the position in the song across the whole second line. */
  @media (max-width: 40rem) {
    .spacer {
      height: 120px;
    }

    .bar {
      grid-template-columns: minmax(0, 1fr) auto;
      grid-template-areas:
        'track extras'
        'controls seek';
      padding: 8px 12px calc(8px + env(safe-area-inset-bottom));
    }

    .queue {
      padding: 12px 12px 0;
    }
  }
</style>
