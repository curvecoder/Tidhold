<script lang="ts">
  import { onMount } from 'svelte'
  import type { ApiClient } from '../lib/api'
  import { randomTopic } from '../lib/activity'
  import type { ActivityDelivery } from '../lib/contracts'
  import { onSubmit } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'

  let { api }: { api: ApiClient } = $props()

  /** Longest topic ntfy accepts, as the server checks it. */
  const topicMaximumLength = 64

  /** Length of a generated topic, above the server's minimum so that it stays hard to guess. */
  const generatedTopicLength = 24

  let delivery = $state<ActivityDelivery | null>(null)
  let email = $state('')
  let ntfyTopic = $state('')
  let code = $state('')
  let saved = $state(false)
  const loading = new Task()
  const saving = new Task()
  const confirming = new Task()

  // The server's rule for a topic name, checked again by the server.
  const topicPattern = $derived(`[A-Za-z0-9_\\-]{${delivery?.ntfyTopicMinimumLength ?? 1},${topicMaximumLength}}`)

  async function load() {
    await loading.run(async () => {
      delivery = await api.get<ActivityDelivery>('/api/activity/delivery')
      email = delivery.pendingEmail ?? delivery.email ?? ''
      ntfyTopic = delivery.ntfyTopic ?? ''
    })
  }

  async function save() {
    saved = false
    if (await saving.run(() => api.put('/api/activity/delivery', { email: email.trim(), ntfyTopic: ntfyTopic.trim() }))) {
      saved = true
      code = ''
      await load()
    }
  }

  async function confirm() {
    if (await confirming.run(() => api.post('/api/activity/delivery/confirm', { code: code.trim() }))) {
      code = ''
      await load()
    }
  }

  function generateTopic() {
    ntfyTopic = randomTopic(Math.max(generatedTopicLength, delivery?.ntfyTopicMinimumLength ?? 1))
  }

  onMount(() => {
    void load()
  })
</script>

<section class="card">
  <h3>{t('notifications.title')}</h3>
  <ErrorText message={loading.error} />
  {#if delivery}
    <p class="muted">{t('notifications.intro')}</p>
    <form onsubmit={onSubmit(save)}>
      {#if delivery.emailAvailable}
        <label>{t('notifications.email')} <input type="email" bind:value={email} maxlength="254" autocomplete="email" /></label>
        {#if delivery.email && !delivery.pendingEmail}
          <p class="muted">{t('notifications.email-confirmed', { address: delivery.email })}</p>
        {/if}
      {:else}
        <p class="muted">{t('notifications.email-off')}</p>
      {/if}
      {#if delivery.ntfyAvailable}
        <label for="ntfy-topic">{t('notifications.ntfy-topic')}</label>
        <div class="topic">
          <input
            id="ntfy-topic"
            type="text"
            bind:value={ntfyTopic}
            maxlength={topicMaximumLength}
            pattern={topicPattern}
            autocomplete="off"
            spellcheck="false"
          />
          <button type="button" class="secondary" onclick={generateTopic}>{t('notifications.generate')}</button>
        </div>
        <p class="muted">{t('notifications.ntfy-hint', { minimum: delivery.ntfyTopicMinimumLength })}</p>
      {:else}
        <p class="muted">{t('notifications.ntfy-off')}</p>
      {/if}
      <ErrorText message={saving.error} />
      {#if saved}
        <p role="status">{t('notifications.saved')}</p>
      {/if}
      {#if delivery.emailAvailable || delivery.ntfyAvailable}
        <div class="actions"><button disabled={saving.busy}>{t('notifications.save')}</button></div>
      {/if}
    </form>
    {#if delivery.pendingEmail}
      <form onsubmit={onSubmit(confirm)}>
        <p role="status">{t('notifications.email-pending', { address: delivery.pendingEmail })}</p>
        <label>
          {t('notifications.code')}
          <input type="text" bind:value={code} inputmode="numeric" autocomplete="one-time-code" maxlength="16" required />
        </label>
        <ErrorText message={confirming.error} />
        <div class="actions"><button disabled={confirming.busy}>{t('notifications.confirm')}</button></div>
      </form>
    {/if}
  {/if}
</section>

<style>
  .topic {
    display: flex;
    gap: 8px;
  }

  .topic input {
    flex: 1;
  }
</style>
