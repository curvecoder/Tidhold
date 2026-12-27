<script lang="ts">
  import { onMount } from 'svelte'
  import type { ApiClient } from '../lib/api'
  import { t } from '../lib/i18n.svelte'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'

  let { api }: { api: ApiClient } = $props()

  const presencePath = '/api/chat/presence'

  let hidden = $state<boolean | null>(null)
  const loading = new Task()
  const saving = new Task()

  // Saved as soon as it is ticked, like the language: there is nothing else to fill in.
  async function choose(event: Event) {
    const box = event.currentTarget as HTMLInputElement
    const wanted = box.checked
    if (await saving.run(() => api.put(presencePath, { hidden: wanted }))) {
      hidden = wanted
    } else {
      box.checked = !wanted
    }
  }

  onMount(() => {
    void loading.run(async () => {
      hidden = (await api.get<{ hidden: boolean }>(presencePath)).hidden
    })
  })
</script>

<section class="card">
  <h3>{t('presence.title')}</h3>
  <ErrorText message={loading.error} />
  {#if hidden !== null}
    <p class="muted">{t('presence.intro')}</p>
    <label class="check">
      <input type="checkbox" checked={hidden} onchange={choose} disabled={saving.busy} />
      {t('presence.hide')}
    </label>
    <p class="muted">{t('presence.hide-detail')}</p>
    <ErrorText message={saving.error} />
  {/if}
</section>

<style>
  .check {
    display: flex;
    align-items: center;
    gap: 8px;
  }
</style>
