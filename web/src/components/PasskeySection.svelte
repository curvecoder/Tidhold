<script lang="ts">
  import { apiPath, type ApiClient } from '../lib/api'
  import type { AccountSecurity } from '../lib/contracts'
  import { formatDateTime, onSubmit } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { createPasskeyCredential, passkeysSupported } from '../lib/passkeys'
  import { Reauthentication } from '../lib/reauthentication.svelte'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'
  import ReauthenticationDialog from './ReauthenticationDialog.svelte'

  let { api, security, onChanged }: { api: ApiClient; security: AccountSecurity; onChanged: () => Promise<void> } = $props()

  let name = $state('')
  let currentPassword = $state('')
  const task = new Task()
  // Once the account has a second factor, its owner is asked for both factors before one changes (ADR 0077).
  const sensitive = new Reauthentication(task)
  const hasSecondFactor = $derived(security.twoFactorEnabled || security.passkeys.length > 0)

  // Read again after a failure too: a recovery code may be spent, or the factors changed in another window.
  async function change(work: () => Promise<void>) {
    await sensitive.run(work)
    if (!sensitive.waiting) {
      await onChanged()
    }
  }

  async function confirmed() {
    await sensitive.confirmed()
    await onChanged()
  }

  async function add() {
    await change(async () => {
      const options = await api.post<unknown>('/api/account/passkeys/options')
      const credential = await createPasskeyCredential(options)
      await api.post('/api/account/passkeys', { credential, name: name.trim(), currentPassword })
      name = currentPassword = ''
    })
  }

  // The passkey being removed, once the user asked for it.
  let removed: { id: string; name: string } | null = $state(null)

  function askRemoval(id: string, label: string) {
    removed = { id, name: label }
    task.error = ''
  }

  function keep() {
    removed = null
    task.error = ''
  }

  async function remove() {
    const id = removed?.id
    if (id === undefined) {
      return
    }

    await change(async () => {
      await api.post(`${apiPath('account', 'passkeys', id)}/remove`, { currentPassword: '' })
      removed = null
    })
  }
</script>

<section class="card">
  <h3>{t('passkeys.title')}</h3>
  <p class="muted">{t('passkeys.intro')}</p>
  {#if security.passkeys.length > 0}
    <table>
      <thead><tr><th>{t('passkeys.column.name')}</th><th>{t('passkeys.column.added')}</th><th></th></tr></thead>
      <tbody>
        {#each security.passkeys as passkey (passkey.id)}
          <tr>
            <td>{passkey.name ?? t('passkeys.unnamed')}</td>
            <td>{formatDateTime(passkey.createdAt)}</td>
            <td>
              <button type="button" class="danger" disabled={task.busy} onclick={() => askRemoval(passkey.id, passkey.name ?? t('passkeys.unnamed'))}>{t('passkeys.remove')}</button>
            </td>
          </tr>
        {/each}
      </tbody>
    </table>
  {/if}
  {#if removed !== null}
    <form onsubmit={onSubmit(remove)}>
      <p><strong>{t('passkeys.remove-confirm', { name: removed.name })}</strong> {t('passkeys.remove-detail')}</p>
      <ErrorText message={task.error} />
      <div class="actions">
        <button class="danger" disabled={task.busy}>{t('passkeys.remove-submit')}</button>
        <button type="button" class="secondary" disabled={task.busy} onclick={keep}>{t('passkeys.remove-cancel')}</button>
      </div>
    </form>
  {:else if passkeysSupported()}
    <form onsubmit={onSubmit(add)}>
      <label>{t('passkeys.name')} <input bind:value={name} required placeholder={t('passkeys.name-placeholder')} /></label>
      {#if !hasSecondFactor}
        <label>{t('passkeys.current-password')} <input type="password" bind:value={currentPassword} required autocomplete="current-password" /></label>
      {/if}
      <ErrorText message={task.error} />
      <div class="actions"><button disabled={task.busy}>{t('passkeys.add')}</button></div>
    </form>
  {:else}
    <p>{t('passkeys.unsupported')}</p>
  {/if}
</section>

{#if sensitive.waiting}
  <ReauthenticationDialog
    {api}
    confirmPath="/api/account/reauthentication"
    optionsPath="/api/account/reauthentication/passkey-options"
    reason={t('reauthentication.reason-factors')}
    acceptsRecoveryCode
    onConfirmed={confirmed}
    onCancel={() => sensitive.cancel()}
  />
{/if}
