<script lang="ts">
  import { onMount } from 'svelte'
  import { apiPath, type ApiClient } from '../lib/api'
  import type { DeletedAccountListing, DeletedAccountSummary } from '../lib/contracts'
  import { formatSize } from '../lib/files'
  import { formatDateTime } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'

  let { api }: { api: ApiClient } = $props()

  let accounts = $state<DeletedAccountSummary[]>([])
  const acting = new Task()

  async function load() {
    accounts = (await api.get<DeletedAccountListing>('/api/admin/deleted-accounts')).accounts
  }

  async function remove(account: DeletedAccountSummary) {
    if (confirm(t('deleted-accounts.remove-confirm', { name: account.userName }))) {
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
    <h3>{t('deleted-accounts.title')}</h3>
    <p class="muted">{t('deleted-accounts.intro-before')} <code>deleted</code> {t('deleted-accounts.intro-after')}</p>
    <ErrorText message={acting.error} />
    <table aria-label={t('deleted-accounts.title')}>
      <thead><tr><th>{t('deleted-accounts.column.user')}</th><th>{t('deleted-accounts.column.files-kept')}</th><th class="detail">{t('deleted-accounts.column.deleted')}</th><th>{t('deleted-accounts.column.actions')}</th></tr></thead>
      <tbody>
        {#each accounts as account (account.id)}
          <tr>
            <td><strong>{account.displayName}</strong><br /><span class="muted">{account.userName}</span></td>
            <td>{formatSize(account.sizeBytes)}{#if account.locationName}<br /><span class="muted">{account.locationName}</span>{/if}</td>
            <td class="detail">{formatDateTime(account.deletedAt)}<br /><span class="muted">{t('deleted-accounts.deleted-by', { name: account.deletedBy })}</span></td>
            <td class="actions">
              <button type="button" class="danger" disabled={acting.busy} onclick={() => remove(account)}>{t('deleted-accounts.remove-files')}</button>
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
