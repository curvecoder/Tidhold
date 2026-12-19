<script lang="ts">
  import { onMount } from 'svelte'
  import { apiPath, type ApiClient } from '../lib/api'
  import type { BlockedNetworkSummary } from '../lib/contracts'
  import { formatDateTime, onSubmit } from '../lib/forms'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'

  let { api }: { api: ApiClient } = $props()

  // Durations offered in the form, in the server's TimeSpan form; the server bounds them with Tidhold:BlockList:MaximumDuration.
  const durations = [
    { label: 'No end', value: '' },
    { label: '1 hour', value: '01:00:00' },
    { label: '1 day', value: '1.00:00:00' },
    { label: '7 days', value: '7.00:00:00' },
    { label: '30 days', value: '30.00:00:00' },
  ]

  let entries = $state<BlockedNetworkSummary[]>([])
  let network = $state('')
  let reason = $state('')
  let duration = $state('')
  const task = new Task()

  async function load() {
    entries = await api.get<BlockedNetworkSummary[]>('/api/admin/blocked-networks')
  }

  async function add() {
    const added = await task.run(async () => {
      await api.post('/api/admin/blocked-networks', { network, reason, duration: duration === '' ? null : duration })
      await load()
    })
    if (added) {
      network = reason = ''
    }
  }

  async function remove(entry: BlockedNetworkSummary) {
    if (confirm(`Unblock ${entry.network}?`)) {
      await task.run(async () => {
        await api.delete(apiPath('admin', 'blocked-networks', entry.id))
        await load()
      })
    }
  }

  onMount(() => {
    void task.run(load)
  })
</script>

<section class="card">
  <h3>Block a network</h3>
  <p class="muted">Requests from a blocked network are refused before anything else. Your own address and the proxy cannot be blocked.</p>
  <form class="inline" onsubmit={onSubmit(add)}>
    <label>Network or address <input bind:value={network} required placeholder="203.0.113.0/24" autocomplete="off" /></label>
    <label>Reason <input bind:value={reason} autocomplete="off" /></label>
    <label>
      Duration
      <select bind:value={duration}>
        {#each durations as option (option.value)}
          <option value={option.value}>{option.label}</option>
        {/each}
      </select>
    </label>
    <button disabled={task.busy}>Block</button>
  </form>
  <ErrorText message={task.error} />
</section>

<section class="card">
  <h3>Blocked networks</h3>
  {#if entries.length === 0}
    <p class="muted">No network is blocked.</p>
  {:else}
    <table>
      <thead><tr><th>Network</th><th>Reason</th><th>Until</th><th></th></tr></thead>
      <tbody>
        {#each entries as entry (entry.id)}
          <tr>
            <td><code>{entry.network}</code></td>
            <td>{entry.reason}</td>
            <td>{entry.expiresAt === null ? 'Removed by hand' : formatDateTime(entry.expiresAt)}</td>
            <td><button type="button" class="secondary" disabled={task.busy} onclick={() => remove(entry)}>Unblock</button></td>
          </tr>
        {/each}
      </tbody>
    </table>
  {/if}
</section>
