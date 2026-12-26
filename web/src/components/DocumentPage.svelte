<script lang="ts">
  import { canvasDensity } from '../lib/documents'
  import { t } from '../lib/i18n.svelte'
  import { isCancelled, type PdfDocument, type PdfPage } from '../lib/pdf'

  let { document, number, width, ratio, stage, onFailed }: {
    document: PdfDocument
    number: number
    width: number
    ratio: number
    /** The element that scrolls the pages. */
    stage: HTMLElement | undefined
    onFailed: (error: unknown) => void
  } = $props()

  let sheet: HTMLDivElement | undefined = $state()
  let canvas: HTMLCanvasElement | undefined = $state()
  let loaded: PdfPage | null = null
  let near = $state(false)
  let drawn = $state(false)
  // Pages mostly share the size of the first one, which stands in until this page is read.
  let ownRatio = $state<number | null>(null)
  const height = $derived(width * (ownRatio ?? ratio))

  // Pages are drawn one screen ahead and dropped once far away: a phone cannot hold every page of a long document.
  $effect(() => {
    if (sheet === undefined || stage === undefined) {
      return
    }

    // Without its root, the margin would extend the screen and not the scrolled area, and draw nothing ahead.
    const observer = new IntersectionObserver((entries) => (near = entries.at(-1)?.isIntersecting ?? false), { root: stage, rootMargin: '100% 0px' })
    observer.observe(sheet)
    return () => observer.disconnect()
  })

  $effect(() => {
    if (!near || canvas === undefined) {
      return
    }

    const target = canvas
    let cancel: (() => void) | undefined
    let stopped = false
    void draw(target, width, (stop) => (cancel = stop), () => stopped)
    return () => {
      stopped = true
      cancel?.()
      drawn = false
      // An empty canvas gives its memory back at once.
      target.width = 0
      target.height = 0
    }
  })

  // The decoded images of a page stay in PDF.js until told otherwise, about 35 MB for a scanned page. Zooming keeps them, since
  // the page is drawn again at once. This runs after the drawing above is cancelled, and PDF.js waits for a drawing to end.
  $effect(() => {
    if (near) {
      return () => {
        loaded?.cleanup()
        loaded = null
      }
    }
  })

  async function draw(target: HTMLCanvasElement, cssWidth: number, onStart: (stop: () => void) => void, isStopped: () => boolean) {
    try {
      const page = await document.getPage(number)
      if (isStopped()) {
        return
      }

      loaded = page
      const size = page.getViewport({ scale: 1 })
      ownRatio = size.height / size.width
      const cssHeight = cssWidth * ownRatio
      const viewport = page.getViewport({ scale: (cssWidth / size.width) * canvasDensity(cssWidth, cssHeight, window.devicePixelRatio) })
      target.width = Math.floor(viewport.width)
      target.height = Math.floor(viewport.height)
      const task = page.render({ canvas: target, viewport })
      onStart(() => task.cancel())
      await task.promise
      drawn = true
    } catch (error) {
      if (!isCancelled(error) && !isStopped()) {
        console.warn(`Page ${number} could not be drawn.`, error)
        onFailed(error)
      }
    }
  }
</script>

<div class="sheet" role="img" aria-label={t('document.page', { number })} bind:this={sheet} style:width="{width}px" style:height="{height}px">
  <canvas bind:this={canvas} data-page={number} data-drawn={drawn}></canvas>
</div>

<style>
  .sheet {
    flex: none;
    margin: 0 auto;
    background: #fff;
  }

  canvas {
    display: block;
    width: 100%;
    height: 100%;
  }
</style>
