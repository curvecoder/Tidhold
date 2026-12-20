<script lang="ts">
  import { onMount } from 'svelte'
  import { apiPath, type ApiClient } from '../lib/api'
  import type { RestoredEntry, TrashEntry, TrashListing } from '../lib/contracts'
  import { formatSize, parentOf } from '../lib/files'
  import { formatDateTime } from '../lib/forms'
  import { kindOf } from '../lib/kinds'
  import { hrefOf } from '../lib/router'
  import { expiryText } from '../lib/trash'
  import { Task } from '../lib/task.svelte'
  import ErrorText from '../components/ErrorText.svelte'
  import KindIcon from '../components/KindIcon.svelte'

  let { api }: { api: ApiClient } = $props()

  let listing = $state<TrashListing | null>(null)
  let restored = $state<RestoredEntry | null>(null)
  const loading = new Task()

  const folderText = (entry: TrashEntry) => (parentOf(entry.path) === '' ? 'Your files' : parentOf(entry.path))

  async function load() {
    await loading.run(async () => {
      listing = await api.get<TrashListing>('/api/trash')
    })
  }

  async function restore(entry: TrashEntry) {
    restored = null
    await loading.run(async () => {
      restored = await api.post<RestoredEntry>(`${apiPath('trash', entry.id)}/restore`)
    })
    await load()
  }

  async function deleteForever(entry: TrashEntry) {
    const what = entry.isFolder ? `the folder ${entry.name} and everything in it` : entry.name
    if (confirm(`Delete ${what} for good? This cannot be undone.`)) {
      await loading.run(() => api.delete(apiPath('trash', entry.id)))
      await load()
    }
  }

  async function empty() {
    if (confirm('Delete everything in the trash for good? This cannot be undone.')) {
      restored = null
      await loading.run(() => api.delete('/api/trash'))
      await load()
    }
  }

  onMount(() => {
    void load()
  })
</script>

<div class="toolbar">
  <h2>Trash</h2>
  {#if listing !== null && listing.items.length > 0}
    <button type="button" class="danger" onclick={empty}>Empty trash</button>
  {/if}
</div>
<ErrorText message={loading.error} />

{#if restored !== null}
  <p class="notice" role="status">
    Restored to <a href={hrefOf({ name: 'files', path: parentOf(restored.path) })}>{restored.path}</a>
  </p>
{/if}

{#if listing !== null}
  <p class="muted">
    Deleted files and folders stay here {listing.retentionDays} days, then they are deleted for good. Deleted by someone you share a
    folder with, they come to your trash.
  </p>
  {#if listing.items.length === 0}
    <p class="muted">The trash is empty.</p>
  {:else}
    <table aria-label="Trash">
      <thead>
        <tr><th scope="col">Name</th><th scope="col" class="detail">Was in</th><th scope="col" class="detail">Size</th><th scope="col">Deleted</th><th scope="col"></th></tr>
      </thead>
      <tbody>
        {#each listing.items as entry (entry.id)}
          <tr>
            <td>
              <span class="name"><KindIcon kind={kindOf(entry.name, entry.isFolder)} />{entry.name}</span>
              <span class="details">{folderText(entry)} · <span class="figure">{formatSize(entry.size)}</span></span>
            </td>
            <td class="detail">{folderText(entry)}</td>
            <td class="detail figure">{formatSize(entry.size)}</td>
            <td>
              {formatDateTime(entry.deletedAt)} by {entry.deletedBy}
              <span class="expiry">{expiryText(entry.expiresAt, new Date())}</span>
            </td>
            <td>
              <div class="actions">
                <button type="button" class="secondary" onclick={() => restore(entry)} aria-label={`Restore ${entry.name}`}>Restore</button>
                <button type="button" class="danger" onclick={() => deleteForever(entry)} aria-label={`Delete ${entry.name} for good`}>Delete for good</button>
              </div>
            </td>
          </tr>
        {/each}
      </tbody>
    </table>
  {/if}
{/if}

<style>
  .toolbar {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    justify-content: space-between;
    gap: 8px;
  }

  .name {
    display: inline-flex;
    align-items: center;
    gap: 10px;
  }

  .expiry {
    display: block;
    color: var(--muted);
    font-size: 13px;
  }

  .details {
    display: none;
    margin-top: 4px;
    color: var(--muted);
    font-size: 12px;
  }

  td .actions {
    justify-content: flex-end;
  }

  @media (max-width: 40rem) {
    .detail {
      display: none;
    }

    .details {
      display: block;
    }

    td .actions {
      flex-direction: column;
      align-items: stretch;
    }
  }

  .notice {
    padding: 8px 12px;
    border-radius: var(--radius-control);
    background: var(--accent-soft);
  }
</style>
