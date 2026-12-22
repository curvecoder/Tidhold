<script lang="ts">
  import { apiPath, type ApiClient } from '../lib/api'
  import type { AccountSecurity } from '../lib/contracts'
  import { formatDateTime, onSubmit } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { createPasskeyCredential, passkeysSupported } from '../lib/passkeys'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'
  import { PendingQuestion } from '../lib/questions.svelte'
  import QuestionDialog from './QuestionDialog.svelte'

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

  const questions = new PendingQuestion()

  function remove(id: string, label: string) {
    questions.ask({
      title: t('passkeys.remove-confirm', { name: label }),
      message: t('passkeys.remove-detail'),
      confirmLabel: t('passkeys.remove'),
      danger: true,
      run: async () => {
        if (await task.run(() => api.delete(apiPath('account', 'passkeys', id)))) {
          await onChanged()
        }
      },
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
              <button type="button" class="danger" disabled={task.busy} onclick={() => remove(passkey.id, passkey.name ?? t('passkeys.unnamed'))}>{t('passkeys.remove')}</button>
            </td>
          </tr>
        {/each}
      </tbody>
    </table>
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

<QuestionDialog pending={questions} />
