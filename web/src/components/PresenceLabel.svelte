<script lang="ts">
  import type { Presence } from '../lib/contracts'
  import { t } from '../lib/i18n.svelte'

  let { presence }: { presence: Presence } = $props()

  // The word says the state and the dot only repeats it, so that the state never rests on colour alone.
  const labels = { online: 'chat.presence.online', away: 'chat.presence.away', offline: 'chat.presence.offline' } as const
</script>

{#if presence !== null}
  <span class="presence" data-presence={presence}><span class="dot" aria-hidden="true"></span>{t(labels[presence])}</span>
{/if}

<style>
  .presence {
    display: inline-flex;
    align-items: center;
    gap: 4px;
    color: var(--muted);
    font-size: 12px;
    white-space: nowrap;
  }

  .dot {
    width: 8px;
    height: 8px;
    border: 1.5px solid var(--muted);
    border-radius: 50%;
  }

  [data-presence='online'] .dot {
    border-color: light-dark(#2f855a, #6fcf97);
    background: light-dark(#2f855a, #6fcf97);
  }

  [data-presence='away'] .dot {
    border-color: light-dark(#b7791f, #e9b45a);
    background: linear-gradient(90deg, light-dark(#b7791f, #e9b45a) 50%, transparent 50%);
  }
</style>
