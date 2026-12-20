<script lang="ts">
  import { onMount } from 'svelte'
  import { apiPath, type ApiClient } from '../lib/api'
  import type { DeletedAccountListing, DeletedAccountSummary } from '../lib/contracts'
  import { formatSize } from '../lib/files'
  import { formatDateTime } from '../lib/forms'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'

  let { api }: { api: ApiClient } = $props()

  let accounts = $state<DeletedAccountSummary[]>([])
  const acting = new Task()

  async function load() {
    accounts = (await api.get<DeletedAccountListing>('/api/admin/deleted-accounts')).accounts
  }

  async function remove(account: DeletedAccountSummary) {
    if (confirm(`Delete the files of ${account.userName} for good? This cannot be undone.`)) {
      await acting.run(async () => {
        await api.delete(apiPath('admin', 'deleted-accounts', account.id))
        await load()
      })
    }
  }

  onMount(() => {
    void acting.run(load)
  })
</script>

{#if accounts.length > 0 || acting.error}
  <section class="card">
    <h3>Deleted accounts</h3>
    <p class="muted">Their files are kept in the <code>deleted</code> folder of their storage location until you remove them.</p>
    <ErrorText message={acting.error} />
    <table aria-label="Deleted accounts">
      <thead><tr><th>User</th><th>Files kept</th><th class="detail">Deleted</th><th>Actions</th></tr></thead>
      <tbody>
        {#each accounts as account (account.id)}
          <tr>
            <td><strong>{account.displayName}</strong><br /><span class="muted">{account.userName}</span></td>
            <td>{formatSize(account.sizeBytes)}{#if account.locationName}<br /><span class="muted">{account.locationName}</span>{/if}</td>
            <td class="detail">{formatDateTime(account.deletedAt)}<br /><span class="muted">by {account.deletedBy}</span></td>
            <td class="actions">
              <button type="button" class="danger" disabled={acting.busy} onclick={() => remove(account)}>Remove files</button>
            </td>
          </tr>
        {/each}
      </tbody>
    </table>
  </section>
{/if}

<style>
  @media (max-width: 40rem) {
    .detail {
      display: none;
    }
  }
</style>
