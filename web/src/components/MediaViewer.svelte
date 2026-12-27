<script lang="ts">
  import { onMount } from 'svelte'
  import { closeOnBack } from '../lib/back'
  import { contentUrl } from '../lib/files'
  import { t } from '../lib/i18n.svelte'
  import { openModal } from '../lib/modal'
  import { mediaUrl, stepIndex, swipeStep, type MediaItem } from '../lib/media'
  import ChevronLeft from '@lucide/svelte/icons/chevron-left'
  import ChevronRight from '@lucide/svelte/icons/chevron-right'
  import Download from '@lucide/svelte/icons/download'
  import X from '@lucide/svelte/icons/x'

  let { items, start, share, onClose }: { items: MediaItem[]; start: number; share?: string; onClose: () => void } = $props()

  // Starts on the file the user opened, then moves on its own.
  // svelte-ignore state_referenced_locally
  let path = $state(items[start].path)
  // Followed by its path: the list changes when a file of the folder is deleted or added meanwhile.
  const index = $derived(items.findIndex((entry) => entry.path === path))
  const item = $derived(items[Math.max(0, index)])
  const glyph = { size: 18, strokeWidth: 1.5, 'aria-hidden': true } as const

  let dialog: HTMLDialogElement | undefined = $state()
  let pointer: { x: number; y: number } | null = null

  onMount(() => openModal(dialog))

  // The file on screen was deleted.
  $effect(() => {
    if (index < 0) {
      onClose()
    }
  })

  $effect(() => closeOnBack(() => onClose()))

  function move(delta: number) {
    path = items[stepIndex(index, delta, items.length)].path
  }

  function onKey(event: KeyboardEvent) {
    // On the video itself, the arrows move through the film.
    if (event.target instanceof HTMLVideoElement) {
      return
    }

    if (event.key === 'ArrowRight') {
      move(1)
    } else if (event.key === 'ArrowLeft') {
      move(-1)
    }
  }

  function onPointerUp(event: PointerEvent) {
    if (pointer !== null) {
      move(swipeStep(event.clientX - pointer.x, event.clientY - pointer.y))
    }

    pointer = null
  }
</script>

<!-- Escape closes the native dialog itself, and its close event closes the viewer. -->
<dialog class="viewer" aria-label={t('viewer.label', { name: item.name })} bind:this={dialog} onkeydown={onKey} onclose={onClose}>
  <header>
    <p class="title">
      <span class="name">{item.name}</span>
      <span class="position figure">{t('viewer.position', { index: index + 1, count: items.length })}</span>
    </p>
    <a class="button icon" href={contentUrl(item.path, share)} download={item.name} aria-label={t('viewer.download', { name: item.name })} title={t('viewer.download', { name: item.name })}><Download {...glyph} /></a>
    <button type="button" class="icon" onclick={onClose} aria-label={t('viewer.close')} title={t('viewer.close')}><X {...glyph} /></button>
  </header>

  <!-- Swiping left or right on a phone moves through the files. The stage takes no keyboard focus of its own. -->
  <div
    class="stage"
    role="presentation"
    onpointerdown={(event) => (pointer = { x: event.clientX, y: event.clientY })}
    onpointerup={onPointerUp}
    onpointercancel={() => (pointer = null)}
  >
    {#key item.path}
      {#if item.kind === 'image'}
        <img src={mediaUrl(item.path, share)} alt={item.name} draggable="false" />
      {:else}
        <!-- Family videos have no captions to offer. Songs never come here: they play in the player bar. -->
        <!-- svelte-ignore a11y_media_has_caption -->
        <video src={mediaUrl(item.path, share)} controls preload="metadata"></video>
      {/if}
    {/key}
  </div>

  <button type="button" class="icon step previous" onclick={() => move(-1)} disabled={index === 0} aria-label={t('viewer.previous')} title={t('viewer.previous')}><ChevronLeft {...glyph} /></button>
  <button type="button" class="icon step next" onclick={() => move(1)} disabled={index === items.length - 1} aria-label={t('viewer.next')} title={t('viewer.next')}><ChevronRight {...glyph} /></button>
</dialog>

<style>
  .viewer {
    position: fixed;
    inset: 0;
    display: grid;
    width: 100%;
    max-width: none;
    height: 100%;
    max-height: none;
    margin: 0;
    padding: 0;
    border: 0;
    grid-template-rows: auto minmax(0, 1fr);
    grid-template-columns: minmax(0, 1fr);
    background: rgb(12 12 13 / 96%);
    color: #e8e8e6;
    outline: none;
  }

  header {
    display: flex;
    align-items: center;
    gap: 8px;
    padding: 12px 16px;
  }

  .title {
    display: flex;
    flex: 1;
    min-width: 0;
    align-items: baseline;
    gap: 12px;
    margin: 0;
  }

  .name {
    overflow: hidden;
    white-space: nowrap;
    text-overflow: ellipsis;
  }

  .position {
    flex: none;
    color: #a3a3a0;
    font-size: 0.875rem;
  }

  /* A flex box with a definite size: a percentage max-height on the photo only applies against a definite height. In the
     grid it had, the row sized itself to the photo and a large photo spilled past the screen. */
  .stage {
    display: flex;
    align-items: center;
    justify-content: center;
    min-width: 0;
    min-height: 0;
    overflow: hidden;
    padding: 0 64px 24px;
    touch-action: pan-y;
  }

  img,
  video {
    max-width: 100%;
    max-height: 100%;
    object-fit: contain;
    border-radius: 4px;
    user-select: none;
  }

  .step {
    position: absolute;
    top: 50%;
    transform: translateY(-50%);
  }

  .previous {
    left: 12px;
  }

  .next {
    right: 12px;
  }

  @media (width < 640px) {
    .stage {
      padding: 0 8px 16px;
    }

    .step {
      top: auto;
      bottom: 16px;
      transform: none;
    }
  }
</style>
