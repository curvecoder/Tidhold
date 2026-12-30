<script lang="ts">
  import { onMount } from 'svelte'
  import { apiPath, type ApiClient } from '../lib/api'
  import type { DeletedAccountListing, DeletedAccountSummary } from '../lib/contracts'
  import { formatSize } from '../lib/files'
  import { formatDateTime } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { Reauthentication } from '../lib/reauthentication.svelte'
  import { Task } from '../lib/task.svelte'
  import ConfirmDialog from './ConfirmDialog.svelte'
  import ErrorText from './ErrorText.svelte'
  import ReauthenticationDialog from './ReauthenticationDialog.svelte'

  let { api }: { api: ApiClient } = $props()

  let accounts = $state<DeletedAccountSummary[]>([])
  const acting = new Task()
  const sensitive = new Reauthentication(acting)
  let removing = $state<DeletedAccountSummary | null>(null)

  async function load() {
    accounts = (await api.get<DeletedAccountListing>('/api/admin/deleted-accounts')).accounts
  }

  async function remove() {
    const account = removing
    if (account !== null) {
      await sensitive.run(async () => {
        await api.delete(apiPath('admin', 'deleted-accounts', account.id))
        await load()
      })
      removing = null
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
            <td><div class="actions">
              <button type="button" class="danger" disabled={acting.busy} onclick={() => (removing = account)}>{t('deleted-accounts.remove-files')}</button>
            </div></td>
          </tr>
        {/each}
      </tbody>
    </table>
  </section>
{/if}

{#if removing}
  <ConfirmDialog
    title={t('deleted-accounts.remove-confirm', { name: removing.userName })}
    message={t('deleted-accounts.remove-detail')}
    confirmLabel={t('deleted-accounts.remove-files')}
    danger
    busy={acting.busy}
    onConfirm={remove}
    onCancel={() => (removing = null)}
  />
{/if}

{#if sensitive.waiting}
  <ReauthenticationDialog {api} onConfirmed={() => sensitive.confirmed()} onCancel={() => sensitive.cancel()} />
{/if}

<style>
  @media (max-width: 40rem) {
    .detail {
      display: none;
    }
  }
</style>
