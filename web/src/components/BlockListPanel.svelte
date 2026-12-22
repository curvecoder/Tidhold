<script lang="ts">
  import { onMount } from 'svelte'
  import { apiPath, type ApiClient } from '../lib/api'
  import type { BlockedNetworkSummary } from '../lib/contracts'
  import { formatDateTime, onSubmit } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { blockReason } from '../lib/networks'
  import { Task } from '../lib/task.svelte'
  import ConfirmDialog from './ConfirmDialog.svelte'
  import ErrorText from './ErrorText.svelte'

  let { api }: { api: ApiClient } = $props()

  // Durations offered in the form, in the server's TimeSpan form. The server bounds them with Tidhold:BlockList:MaximumDuration.
  const durations = [
    { label: 'block-list.duration.none', value: '' },
    { label: 'block-list.duration.hour', value: '01:00:00' },
    { label: 'block-list.duration.day', value: '1.00:00:00' },
    { label: 'block-list.duration.week', value: '7.00:00:00' },
    { label: 'block-list.duration.month', value: '30.00:00:00' },
  ]

  let entries = $state<BlockedNetworkSummary[]>([])
  let network = $state('')
  let reason = $state('')
  let duration = $state('')
  let unblocking = $state<BlockedNetworkSummary | null>(null)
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

  async function remove() {
    const entry = unblocking
    if (entry !== null) {
      await task.run(async () => {
        await api.delete(apiPath('admin', 'blocked-networks', entry.id))
        await load()
      })
      unblocking = null
    }
  }

  onMount(() => {
    void task.run(load)
  })
</script>

<section class="card">
  <h3>{t('block-list.block-title')}</h3>
  <p class="muted">{t('block-list.block-intro')}</p>
  <form class="inline" onsubmit={onSubmit(add)}>
    <label>{t('block-list.network')} <input bind:value={network} required placeholder="203.0.113.0/24" autocomplete="off" /></label>
    <label>{t('block-list.reason')} <input bind:value={reason} autocomplete="off" /></label>
    <label>
      {t('block-list.duration')}
      <select bind:value={duration}>
        {#each durations as option (option.value)}
          <option value={option.value}>{t(option.label)}</option>
        {/each}
      </select>
    </label>
    <button disabled={task.busy}>{t('block-list.block')}</button>
  </form>
  <ErrorText message={task.error} />
</section>

<section class="card">
  <h3>{t('block-list.blocked-title')}</h3>
  {#if entries.length === 0}
    <p class="muted">{t('block-list.none')}</p>
  {:else}
    <table>
      <thead><tr><th>{t('block-list.column.network')}</th><th>{t('block-list.column.reason')}</th><th>{t('block-list.column.since')}</th><th>{t('block-list.column.until')}</th><th></th></tr></thead>
      <tbody>
        {#each entries as entry (entry.id)}
          <tr>
            <td><code>{entry.network}</code></td>
            <td>
              {#if entry.automatic}<span class="automatic">{t('block-list.automatic')}</span>{/if}
              {blockReason(entry, t)}
            </td>
            <td>{formatDateTime(entry.createdAt)}</td>
            <td>{entry.expiresAt === null ? t('block-list.removed-by-hand') : formatDateTime(entry.expiresAt)}</td>
            <td><button type="button" class="secondary" disabled={task.busy} onclick={() => (unblocking = entry)}>{t('block-list.unblock')}</button></td>
          </tr>
        {/each}
      </tbody>
    </table>
  {/if}
</section>

{#if unblocking}
  <ConfirmDialog
    title={t('block-list.unblock-confirm', { network: unblocking.network })}
    message={t('block-list.unblock-detail')}
    confirmLabel={t('block-list.unblock')}
    busy={task.busy}
    onConfirm={remove}
    onCancel={() => (unblocking = null)}
  />
{/if}

<style>
  .automatic {
    display: inline-block;
    margin-right: 0.4rem;
    padding: 0 0.4rem;
    border: 1px solid currentColor;
    border-radius: 0.25rem;
    font-size: 0.85em;
  }
</style>
