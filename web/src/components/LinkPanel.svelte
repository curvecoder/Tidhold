<script lang="ts">
  import { onMount } from 'svelte'
  import { apiPath, type ApiClient } from '../lib/api'
  import type { LinkCreated, LinkLimits, LinkSummary } from '../lib/contracts'
  import { formatDateTime, onSubmit } from '../lib/forms'
  import { downloadsText, expiryAfterDays, publicLinkUrl } from '../lib/links'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'

  let { api, path, name, isFolder, onClose }: { api: ApiClient; path: string; name: string; isFolder: boolean; onClose: () => void } = $props()

  let limits = $state<LinkLimits | null>(null)
  let days = $state(1)
  let password = $state('')
  let downloadLimit = $state<number | null>(null)
  let created = $state<{ url: string; expiresAt: string } | null>(null)
  let copied = $state(false)
  let existing = $state<LinkSummary[]>([])
  const task = new Task()

  // The owner's links are few (a setting caps them), so the panel keeps those to this entry from the full list.
  async function loadExisting() {
    existing = (await api.get<LinkSummary[]>('/api/links')).filter((link) => link.path === path)
  }

  onMount(() => {
    void task.run(async () => {
      limits = await api.get<LinkLimits>('/api/links/limits')
      days = limits.defaultDays
      await loadExisting()
    })
  })

  async function revoke(link: LinkSummary) {
    if (confirm(`Revoke the public link to ${name}? It stops working at once.`)) {
      await task.run(async () => {
        await api.delete(apiPath('links', link.id))
        await loadExisting()
      })
    }
  }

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
      await loadExisting()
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
  <h4>Links to {name}</h4>
  {#if existing.length === 0}
    <p class="muted">No public link to this {isFolder ? 'folder' : 'file'} works now.</p>
  {:else}
    <ul class="links">
      {#each existing as link (link.id)}
        <li>
          <span>Expires {formatDateTime(link.expiresAt)} · downloads {downloadsText(link.downloads, link.downloadLimit)}{link.hasPassword ? ' · password' : ''}</span>
          <button type="button" class="danger" onclick={() => revoke(link)} aria-label={`Revoke the link that expires ${formatDateTime(link.expiresAt)}`}>Revoke</button>
        </li>
      {/each}
    </ul>
  {/if}
  <div class="actions">
    <button type="button" class="secondary" onclick={onClose}>Close</button>
  </div>
</section>

<style>
  .links {
    list-style: none;
    margin: 0 0 16px;
    padding: 0;
    display: grid;
    gap: 8px;
  }

  .links li {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    justify-content: space-between;
    gap: 8px;
  }
</style>
