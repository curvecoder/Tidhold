<script lang="ts">
  import { t } from '../lib/i18n.svelte'

  let {
    text,
    label = t('link-box.copy'),
    copiedLabel = t('link-box.copied'),
    primary = false,
  }: { text: string; label?: string; copiedLabel?: string; primary?: boolean } = $props()

  // The text copied, not a flag: once another secret takes its place on screen, the button must not say it was copied.
  let copied = $state<string | null>(null)
  let refused = $state(false)

  async function copy() {
    const wanted = text
    try {
      await navigator.clipboard.writeText(wanted)
      copied = wanted
      refused = false
    } catch (error) {
      // The browser or the user refused the clipboard. The text stays on screen, to be copied by hand.
      console.warn('The text could not be copied.', error)
      refused = true
    }
  }
</script>

<button type="button" class={primary ? '' : 'secondary'} onclick={copy}>{copied === text ? copiedLabel : label}</button>
{#if refused}<span class="error" role="alert">{t('link-box.copy-refused')}</span>{/if}
