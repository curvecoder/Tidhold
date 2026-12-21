<script lang="ts">
  import { onMount } from 'svelte'
  import type { ApiClient } from '../lib/api'
  import type { AccountSecurity } from '../lib/contracts'
  import { onSubmit } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { getPasskeyCredential } from '../lib/passkeys'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'

  let { api, onConfirmed, onCancel }: { api: ApiClient; onConfirmed: () => void; onCancel: () => void } = $props()

  const id = $props.id()
  let dialog: HTMLDialogElement | undefined = $state()
  let passwordField: HTMLInputElement | undefined = $state()
  let security = $state<AccountSecurity | null>(null)
  let password = $state('')
  let code = $state('')
  let usePasskey = $state(false)
  const task = new Task()

  const canSwitch = $derived(security !== null && security.twoFactorEnabled && security.passkeys.length > 0)

  onMount(() => {
    // The button that opened the dialog gets the focus back, as with the other dialogs of the interface.
    const opener = document.activeElement instanceof HTMLElement ? document.activeElement : null
    dialog?.showModal()
    passwordField?.focus()
    // An account without the authenticator app holds a passkey, since administration asks for two factors.
    void task.run(async () => {
      security = await api.get<AccountSecurity>('/api/account/security')
      usePasskey = !security.twoFactorEnabled
    })
    return () => opener?.focus()
  })

  async function confirm() {
    const confirmed = await task.run(async () => {
      if (usePasskey) {
        const options = await api.post<unknown>('/api/admin/reauthentication/passkey-options')
        const credential = await getPasskeyCredential(options)
        await api.post('/api/admin/reauthentication', { password, credential })
      } else {
        await api.post('/api/admin/reauthentication', { password, code })
      }
    })
    if (confirmed) {
      onConfirmed()
    }
  }
</script>

<!-- Escape closes the native dialog itself, and its close event is the cancellation. -->
<dialog bind:this={dialog} class="reauthentication" aria-labelledby="{id}-title" aria-describedby="{id}-intro" onclose={onCancel}>
  <h2 id="{id}-title">{t('reauthentication.title')}</h2>
  <p id="{id}-intro">{usePasskey ? t('reauthentication.intro-passkey') : t('reauthentication.intro-code')}</p>
  <form onsubmit={onSubmit(confirm)}>
    <label>
      {t('reauthentication.password')}
      <input bind:this={passwordField} type="password" bind:value={password} required autocomplete="current-password" />
    </label>
    {#if !usePasskey}
      <label>
        {t('reauthentication.code')}
        <input bind:value={code} required inputmode="numeric" autocomplete="one-time-code" />
      </label>
    {/if}
    {#if canSwitch}
      <button type="button" class="secondary" onclick={() => (usePasskey = !usePasskey)}>
        {usePasskey ? t('reauthentication.use-code') : t('reauthentication.use-passkey')}
      </button>
    {/if}
    <ErrorText message={task.error} />
    <div class="actions">
      <button type="button" class="secondary" onclick={onCancel}>{t('confirm.cancel')}</button>
      <button disabled={task.busy}>{t('reauthentication.confirm')}</button>
    </div>
  </form>
</dialog>

<style>
  .reauthentication {
    box-sizing: border-box;
    width: min(448px, calc(100vw - 32px));
    padding: 24px;
    border: 1px solid var(--border);
    border-radius: var(--radius-card);
    background: var(--surface);
    color: var(--text);
  }

  .reauthentication::backdrop {
    background: rgb(12 12 13 / 48%);
  }

  h2 {
    margin-bottom: 8px;
    font-size: 16px;
  }

  p {
    margin-bottom: 16px;
    color: var(--secondary);
  }

  .actions {
    justify-content: flex-end;
  }
</style>
