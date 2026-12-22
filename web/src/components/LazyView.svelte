<script lang="ts" generics="T">
  import type { Snippet } from 'svelte'
  import type { LazyPart } from '../lib/lazy.svelte'
  import { t } from '../lib/i18n.svelte'

  let { part, children }: { part: LazyPart<T>; children: Snippet<[T]> } = $props()

  $effect(() => {
    void part.load()
  })
</script>

{#if part.value !== null}
  {@render children(part.value)}
{:else if part.failed}
  <div class="failed" role="alert">
    <p>{t('lazy.failed')}</p>
    <button type="button" onclick={() => window.location.reload()}>{t('lazy.reload')}</button>
  </div>
{:else}
  <p class="muted" role="status">{t('lazy.loading')}</p>
{/if}

<style>
  .failed p {
    margin-bottom: 12px;
  }
</style>
