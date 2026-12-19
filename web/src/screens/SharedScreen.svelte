<script lang="ts">
  import { onMount } from 'svelte'
  import { apiPath, type ApiClient } from '../lib/api'
  import type { IncomingShare, LinkSummary, ShareSummary } from '../lib/contracts'
  import { formatDateTime } from '../lib/forms'
  import { downloadsText } from '../lib/links'
  import { hrefOf } from '../lib/router'
  import { Task } from '../lib/task.svelte'
  import ErrorText from '../components/ErrorText.svelte'
  import SharePanel from '../components/SharePanel.svelte'

  let { api }: { api: ApiClient } = $props()

  let incoming = $state<IncomingShare[]>([])
  let owned = $state<ShareSummary[]>([])
  let links = $state<LinkSummary[]>([])
  let managing = $state<{ shareId: string; isOwner: boolean } | null>(null)
  const loading = new Task()

  const labels: Record<IncomingShare['right'], string> = { read: 'Can view', write: 'Can edit', manage: 'Can edit and share' }

  async function load() {
    await loading.run(async () => {
      ;[incoming, owned, links] = await Promise.all([
        api.get<IncomingShare[]>('/api/shares/incoming'),
        api.get<ShareSummary[]>('/api/shares'),
        api.get<LinkSummary[]>('/api/links'),
      ])
    })
  }

  async function revoke(link: LinkSummary) {
    if (confirm(`Revoke the public link to ${link.name}? It stops working at once.`)) {
      await loading.run(() => api.delete(apiPath('links', link.id)))
      await load()
    }
  }

  async function closePanel() {
    managing = null
    await load()
  }

  onMount(() => {
    void load()
  })
</script>

<h2>Shared</h2>
<ErrorText message={loading.error} />

{#if managing !== null}
  <SharePanel {api} target={{ shareId: managing.shareId }} isOwner={managing.isOwner} onClose={closePanel} />
{/if}

<section class="card">
  <h3>Shared with you</h3>
  {#if incoming.length === 0}
    <p class="muted">Nobody has shared a folder with you yet.</p>
  {:else}
    <table aria-label="Shared with you">
      <thead><tr><th scope="col">Folder</th><th scope="col">Owner</th><th scope="col">Your right</th><th scope="col"></th></tr></thead>
      <tbody>
        {#each incoming as share (share.id)}
          <tr>
            <td><a href={hrefOf({ name: 'files', share: share.id, path: '' })}>{share.name}</a></td>
            <td>{share.ownerName}</td>
            <td>{labels[share.right]}</td>
            <td>
              {#if share.right === 'manage'}
                <button type="button" class="secondary" onclick={() => (managing = { shareId: share.id, isOwner: false })} aria-label={`Manage access to ${share.name}`}>Manage access</button>
              {/if}
            </td>
          </tr>
        {/each}
      </tbody>
    </table>
  {/if}
</section>

<section class="card">
  <h3>Shared by you</h3>
  {#if owned.length === 0}
    <p class="muted">You have not shared any folder yet. In your files, the Share with people button of a folder gives other accounts access to it.</p>
  {:else}
    <table aria-label="Shared by you">
      <thead><tr><th scope="col">Folder</th><th scope="col">With</th><th scope="col"></th></tr></thead>
      <tbody>
        {#each owned as share (share.id)}
          <tr>
            <td><a href={hrefOf({ name: 'files', path: share.path })}>{share.path}</a></td>
            <td>{share.grants.length === 0 ? 'Nobody yet' : share.grants.map((grant) => grant.name).join(', ')}</td>
            <td><button type="button" class="secondary" onclick={() => (managing = { shareId: share.id, isOwner: true })} aria-label={`Manage access to ${share.name}`}>Manage access</button></td>
          </tr>
        {/each}
      </tbody>
    </table>
  {/if}
</section>

<section class="card">
  <h3>Public links</h3>
  {#if links.length === 0}
    <p class="muted">You have no public link yet. In your files, the Public link button of a file or folder makes one.</p>
  {:else}
    <table aria-label="Public links">
      <thead>
        <tr><th scope="col">File or folder</th><th scope="col">Expires</th><th scope="col">Downloads</th><th scope="col">Password</th><th scope="col"></th></tr>
      </thead>
      <tbody>
        {#each links as link (link.id)}
          <tr>
            <td>{link.path}{link.isFolder ? '/' : ''}</td>
            <td>{formatDateTime(link.expiresAt)}</td>
            <td>{downloadsText(link.downloads, link.downloadLimit)}</td>
            <td>{link.hasPassword ? 'Yes' : 'No'}</td>
            <td><button type="button" class="danger" onclick={() => revoke(link)} aria-label={`Revoke the link to ${link.name}`}>Revoke</button></td>
          </tr>
        {/each}
      </tbody>
    </table>
  {/if}
</section>
