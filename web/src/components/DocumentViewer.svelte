<script lang="ts">
  import { onMount } from 'svelte'
  import { closeOnBack } from '../lib/back'
  import { documentErrorKey, stepZoom, zoomLevels } from '../lib/documents'
  import { contentUrl } from '../lib/files'
  import { t, tn } from '../lib/i18n.svelte'
  import { openModal } from '../lib/modal'
  import { openPdf, type PdfDocument } from '../lib/pdf'
  import { previewUrl } from '../lib/previews'
  import DocumentPage from './DocumentPage.svelte'
  import Download from '@lucide/svelte/icons/download'
  import X from '@lucide/svelte/icons/x'
  import ZoomIn from '@lucide/svelte/icons/zoom-in'
  import ZoomOut from '@lucide/svelte/icons/zoom-out'

  let { path, name, share, onClose }: { path: string; name: string; share?: string; onClose: () => void } = $props()

  let dialog: HTMLDialogElement | undefined = $state()
  let stage: HTMLDivElement | undefined = $state()
  let stageWidth = $state(0)
  let attempt = $state(0)
  let reopening = $state(false)
  let zoom = $state<number>(zoomLevels[0])
  let opened = $state.raw<{ document: PdfDocument; ratio: number } | null>(null)
  let errorKey = $state<string | null>(null)
  const glyph = { size: 18, strokeWidth: 1.5, 'aria-hidden': true } as const
  const margin = 8
  // Lines of text wider than this are tiring to read on a large screen.
  const widestPage = 900
  const pageWidth = $derived(Math.max(0, Math.min(stageWidth - 2 * margin, widestPage)) * zoom)

  onMount(() => openModal(dialog))

  $effect(() => closeOnBack(() => onClose()))

  // The place being read, kept from the last scroll: once the pages have shrunk the browser may already have moved it.
  let place = { top: 0, left: 0 }
  let formerWidth = 0

  // A change of width, by zoom or rotation, resizes every page above the one being read. Scrolling follows, to stay on it.
  $effect(() => {
    if (stage !== undefined && formerWidth > 0 && pageWidth > 0) {
      const factor = pageWidth / formerWidth
      stage.scrollTo({ top: place.top * factor, left: place.left * factor, behavior: 'instant' })
    }

    formerWidth = pageWidth
  })

  $effect(() => {
    // PDF.js never asks again for a part that failed, so trying again opens the document anew.
    void attempt
    const loading = openPdf(previewUrl(path, share))
    let closed = false
    void (async () => {
      try {
        const document = await loading.promise
        const size = (await document.getPage(1)).getViewport({ scale: 1 })
        if (!closed) {
          // A reopened document takes the place of the former one, which keeps the pages and the reading position.
          opened = { document, ratio: size.height / size.width }
          errorKey = null
          reopening = false
        }
      } catch (error) {
        // Closing the viewer stops the loading, which ends here too and needs no message.
        if (!closed) {
          console.warn('The document could not be opened.', error)
          errorKey = documentErrorKey(error, opened === null ? undefined : 'document.pages-failed')
          reopening = false
        }
      }
    })()
    return () => {
      closed = true
      void loading.destroy()
    }
  })

  function onPageFailed(error: unknown) {
    // While the document reopens, the pages of the former one fail too.
    if (!reopening) {
      errorKey = documentErrorKey(error, 'document.pages-failed')
    }
  }

  function retry() {
    reopening = true
    attempt += 1
  }
</script>

<!-- Escape closes the native dialog itself, and its close event closes the viewer. -->
<dialog class="viewer" aria-label={t('document.label', { name })} bind:this={dialog} onclose={onClose}>
  <header>
    <p class="title">
      <span class="name">{name}</span>
      {#if opened !== null}<span class="count figure" data-testid="page-count">{tn('document.pages', opened.document.numPages)}</span>{/if}
    </p>
    {#if opened !== null}
      <button type="button" class="icon" onclick={() => (zoom = stepZoom(zoom, -1))} disabled={zoom === zoomLevels[0]} aria-label={t('document.zoom-out')} title={t('document.zoom-out')}><ZoomOut {...glyph} /></button>
      <button type="button" class="icon" onclick={() => (zoom = stepZoom(zoom, 1))} disabled={zoom === zoomLevels[zoomLevels.length - 1]} aria-label={t('document.zoom-in')} title={t('document.zoom-in')}><ZoomIn {...glyph} /></button>
    {/if}
    <a class="button icon" href={contentUrl(path, share)} download={name} aria-label={t('viewer.download', { name })} title={t('viewer.download', { name })}><Download {...glyph} /></a>
    <button type="button" class="icon" onclick={onClose} aria-label={t('viewer.close')} title={t('viewer.close')}><X {...glyph} /></button>
  </header>

  {#if errorKey !== null}
    <div class="notice" role="alert">
      <p>{t(errorKey)}</p>
      <button type="button" onclick={retry} disabled={reopening}>{t('document.retry')}</button>
    </div>
  {/if}

  <div class="stage" bind:this={stage} bind:clientWidth={stageWidth} onscroll={() => (place = { top: stage?.scrollTop ?? 0, left: stage?.scrollLeft ?? 0 })}>
    {#if opened === null && errorKey === null}
      <p class="loading" role="status">{t('document.loading')}</p>
    {:else if opened !== null}
      {#each { length: opened.document.numPages }, index (index)}
        <DocumentPage document={opened.document} number={index + 1} width={pageWidth} ratio={opened.ratio} {stage} onFailed={onPageFailed} />
      {/each}
    {/if}
  </div>
</dialog>

<style>
  .viewer {
    position: fixed;
    inset: 0;
    display: flex;
    width: 100%;
    max-width: none;
    height: 100%;
    max-height: none;
    margin: 0;
    padding: 0;
    border: 0;
    flex-direction: column;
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

  .count {
    flex: none;
    color: #a3a3a0;
    font-size: 0.875rem;
  }

  /* The bar is dark in both themes, so its buttons cannot take the colours of the page. */
  header button.icon,
  header .button.icon {
    color: inherit;
  }

  header button.icon:hover:not(:disabled),
  header .button.icon:hover {
    background: rgb(255 255 255 / 14%);
    color: inherit;
  }

  .stage {
    display: flex;
    flex: 1;
    flex-direction: column;
    gap: 8px;
    min-width: 0;
    min-height: 0;
    overflow: auto;
    padding: 0 8px 16px;
    overscroll-behavior: contain;
  }

  .loading {
    margin: auto;
  }

  .notice {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    justify-content: center;
    gap: 12px;
    padding: 0 16px 12px;
  }

  .notice p {
    max-width: 480px;
    margin: 0;
  }
</style>
