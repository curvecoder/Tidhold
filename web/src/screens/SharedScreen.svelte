<script lang="ts">
  import { onMount } from 'svelte'
  import type { ApiClient } from '../lib/api'
  import type { IncomingShare, ShareSummary } from '../lib/contracts'
  import { hrefOf } from '../lib/router'
  import { Task } from '../lib/task.svelte'
  import ErrorText from '../components/ErrorText.svelte'
  import SharePanel from '../components/SharePanel.svelte'

  let { api }: { api: ApiClient } = $props()

  let incoming = $state<IncomingShare[]>([])
  let owned = $state<ShareSummary[]>([])
  let managing = $state<{ shareId: string; isOwner: boolean } | null>(null)
  const loading = new Task()

  const labels: Record<IncomingShare['right'], string> = { read: 'Can view', write: 'Can edit', manage: 'Can edit and share' }

  async function load() {
    await loading.run(async () => {
      ;[incoming, owned] = await Promise.all([api.get<IncomingShare[]>('/api/shares/incoming'), api.get<ShareSummary[]>('/api/shares')])
    })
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
    <p class="muted">You have not shared any folder. Use Share on a folder of your files.</p>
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
