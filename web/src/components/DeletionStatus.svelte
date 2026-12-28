<script lang="ts">
  import { tick } from 'svelte'
  import type { Deletions } from '../lib/deletions.svelte'
  import ErrorText from './ErrorText.svelte'

  let { deletions, message }: { deletions: Deletions; message: string } = $props()

  let status = $state<HTMLParagraphElement>()
  let running = 0

  // The button that asked for the deletion goes away with the actions of its row, and the keyboard would start again from
  // the top of the page. Nothing moves when the user is already somewhere else.
  $effect(() => {
    const count = deletions.names.length
    if (count > running) {
      void keepFocus()
    }

    running = count
  })

  async function keepFocus() {
    await tick()
    const focused = document.activeElement
    if (focused === null || focused === document.body || focused.matches(':disabled')) {
      status?.focus()
    }
  }
</script>

<!-- Always there and empty most of the time: a screen reader announces a change of text, not a text that comes with its element. -->
<p bind:this={status} class="visually-hidden" role="status" tabindex="-1" data-testid="deletion-status">{message}</p>
<!-- By place: two deletions may fail for the same reason, and a repeated key stops the whole page. -->
{#each deletions.errors as error, index (index)}
  <ErrorText message={error} />
{/each}
