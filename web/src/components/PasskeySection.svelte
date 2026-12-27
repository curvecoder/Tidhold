<script lang="ts">
  import { apiPath, type ApiClient } from '../lib/api'
  import type { AccountSecurity } from '../lib/contracts'
  import { formatDateTime, onSubmit } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { createPasskeyCredential, passkeysSupported } from '../lib/passkeys'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'

  let { api, security, onChanged }: { api: ApiClient; security: AccountSecurity; onChanged: () => Promise<void> } = $props()

  let name = $state('')
  let currentPassword = $state('')
  const task = new Task()

  async function add() {
    const added = await task.run(async () => {
      const options = await api.post<unknown>('/api/account/passkeys/options')
      const credential = await createPasskeyCredential(options)
      await api.post('/api/account/passkeys', { credential, name: name.trim(), currentPassword })
    })
    if (added) {
      name = currentPassword = ''
      await onChanged()
    }
  }

  // The passkey being removed, once the user asked for it: like every change of a second factor, it takes the password.
  let removed: { id: string; name: string } | null = $state(null)
  let removalPassword = $state('')
  const removal = new Task()

  function askRemoval(id: string, label: string) {
    removed = { id, name: label }
    removalPassword = removal.error = ''
  }

  async function remove() {
    const id = removed?.id
    if (id !== undefined && (await removal.run(() => api.post(`${apiPath('account', 'passkeys', id)}/remove`, { currentPassword: removalPassword })))) {
      removed = null
      removalPassword = ''
      await onChanged()
    }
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
              <button type="button" class="danger" disabled={removal.busy} onclick={() => askRemoval(passkey.id, passkey.name ?? t('passkeys.unnamed'))}>{t('passkeys.remove')}</button>
            </td>
          </tr>
        {/each}
      </tbody>
    </table>
  {/if}
  {#if removed !== null}
    <form onsubmit={onSubmit(remove)}>
      <p><strong>{t('passkeys.remove-confirm', { name: removed.name })}</strong> {t('passkeys.remove-detail')}</p>
      <label>{t('passkeys.remove-password')} <input type="password" bind:value={removalPassword} required autocomplete="current-password" /></label>
      <ErrorText message={removal.error} />
      <div class="actions">
        <button class="danger" disabled={removal.busy}>{t('passkeys.remove-submit')}</button>
        <button type="button" class="secondary" disabled={removal.busy} onclick={() => (removed = null)}>{t('passkeys.remove-cancel')}</button>
      </div>
    </form>
  {/if}
  {#if passkeysSupported()}
    <form onsubmit={onSubmit(add)}>
      <label>{t('passkeys.name')} <input bind:value={name} required placeholder={t('passkeys.name-placeholder')} /></label>
      <label>{t('passkeys.current-password')} <input type="password" bind:value={currentPassword} required autocomplete="current-password" /></label>
      <ErrorText message={task.error} />
      <div class="actions"><button disabled={task.busy}>{t('passkeys.add')}</button></div>
    </form>
  {:else}
    <p>{t('passkeys.unsupported')}</p>
  {/if}
</section>
