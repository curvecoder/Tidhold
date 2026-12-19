<script lang="ts">
  import { onMount } from 'svelte'
  import type { ApiClient } from '../lib/api'
  import type { LinkCreated, LinkLimits } from '../lib/contracts'
  import { formatDateTime, onSubmit } from '../lib/forms'
  import { expiryAfterDays, publicLinkUrl } from '../lib/links'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'

  let { api, path, name, isFolder, onClose }: { api: ApiClient; path: string; name: string; isFolder: boolean; onClose: () => void } = $props()

  let limits = $state<LinkLimits | null>(null)
  let days = $state(1)
  let password = $state('')
  let downloadLimit = $state<number | null>(null)
  let created = $state<{ url: string; expiresAt: string } | null>(null)
  let copied = $state(false)
  const task = new Task()

  onMount(() => {
    void task.run(async () => {
      limits = await api.get<LinkLimits>('/api/links/limits')
      days = limits.defaultDays
    })
  })

  async function create() {
    await task.run(async () => {
      const result = await api.post<LinkCreated>('/api/links', {
        path,
        expiresAt: expiryAfterDays(new Date(), days),
        password: password.length === 0 ? null : password,
        downloadLimit: downloadLimit === null || downloadLimit === 0 ? null : downloadLimit,
      })
      created = { url: publicLinkUrl(window.location.origin, result.token), expiresAt: result.expiresAt }
      password = ''
    })
  }

  async function copy() {
    if (created !== null) {
      await navigator.clipboard.writeText(created.url)
      copied = true
    }
  }
</script>

<section class="card" aria-label="Public link">
  <h3>Public link to {name}</h3>
  <ErrorText message={task.error} />
  {#if created !== null}
    <p>Copy the link now: it is shown only once. It works until {formatDateTime(created.expiresAt)}.</p>
    <div class="inline">
      <label>
        Link
        <input readonly value={created.url} onfocus={(event) => event.currentTarget.select()} />
      </label>
      <button type="button" onclick={copy}>{copied ? 'Copied' : 'Copy'}</button>
    </div>
  {:else if limits !== null}
    <p class="muted">
      Anyone with the link can download {isFolder ? 'this folder and every file added to it later' : 'this file'}, without an account.
    </p>
    <form onsubmit={onSubmit(create)}>
      <label>
        Expires in (days)
        <input type="number" bind:value={days} min="1" max={limits.maximumDays} required />
      </label>
      <label>
        Password (optional)
        <input type="password" bind:value={password} minlength={limits.passwordMinimumLength} maxlength={limits.passwordMaximumLength} autocomplete="new-password" />
      </label>
      <label>
        Download limit (optional)
        <input type="number" bind:value={downloadLimit} min="1" max={limits.maximumDownloadLimit} />
      </label>
      <button type="submit" disabled={task.busy}>Create link</button>
    </form>
  {/if}
  <div class="actions">
    <button type="button" class="secondary" onclick={onClose}>Close</button>
  </div>
</section>
