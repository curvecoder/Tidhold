<script lang="ts">
  import { onDestroy, type Snippet } from 'svelte'
  import { thumbnailUrl } from '../lib/previews'
  import { thumbnailRetryDelay } from '../lib/thumbnails'

  let { path, share, class: classes = '', fallback }: { path: string; share?: string; class?: string; fallback: Snippet } = $props()

  let shown = $state(true)
  let tries = 0
  let timer: ReturnType<typeof setTimeout> | undefined

  // A folder of photos asks for more thumbnails at once than a small server makes: those it refuses for now are asked again. An
  // image does not tell why it failed, so the address is asked once more for the reason.
  async function failed() {
    shown = false
    const delay = await thumbnailRetryDelay(thumbnailUrl(path, share), tries++)
    if (delay !== null) {
      timer = setTimeout(() => (shown = true), delay)
    }
  }

  onDestroy(() => clearTimeout(timer))
</script>

{#if shown}
  <img class={classes} src={thumbnailUrl(path, share)} alt="" loading="lazy" onerror={failed} />
{:else}
  {@render fallback()}
{/if}
