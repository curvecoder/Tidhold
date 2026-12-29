<script lang="ts">
  import { onMount } from 'svelte'
  import type { ApiClient } from '../lib/api'
  import type { AccountSecurity } from '../lib/contracts'
  import { onSubmit } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { getPasskeyCredential } from '../lib/passkeys'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'

  let {
    api,
    onConfirmed,
    onCancel,
    confirmPath = '/api/admin/reauthentication',
    optionsPath = '/api/admin/reauthentication/passkey-options',
    reason = t('reauthentication.reason'),
  }: {
    api: ApiClient
    onConfirmed: () => void
    onCancel: () => void
    /** Route the password and the second factor are sent to. */
    confirmPath?: string
    optionsPath?: string
    /** Why they are asked for. */
    reason?: string
  } = $props()

  const id = $props.id()
  let dialog: HTMLDialogElement | undefined = $state()
  let passwordField: HTMLInputElement | undefined = $state()
  let security = $state<AccountSecurity | null>(null)
  let password = $state('')
  let code = $state('')
  let usePasskey = $state(false)
  // Outside administration, an account may have the password alone. Nothing more is asked for until this is known.
  let useCode = $state(false)
  const task = new Task()

  const canSwitch = $derived(security !== null && security.twoFactorEnabled && security.passkeys.length > 0)

  onMount(() => {
    // The button that opened the dialog gets the focus back, as with the other dialogs of the interface.
    const opener = document.activeElement instanceof HTMLElement ? document.activeElement : null
    dialog?.showModal()
    passwordField?.focus()
    void task.run(readSecurity)
    return () => opener?.focus()
  })

  async function readSecurity() {
    security = await api.get<AccountSecurity>('/api/account/security')
    useCode = security.twoFactorEnabled
    usePasskey = !security.twoFactorEnabled && security.passkeys.length > 0
  }

  async function confirm() {
    // The first reading failed: the second factor to ask for is not known yet.
    if (security === null && (!(await task.run(readSecurity)) || useCode || usePasskey)) {
      return
    }

    const confirmed = await task.run(async () => {
      if (usePasskey) {
        const options = await api.post<unknown>(optionsPath)
        const credential = await getPasskeyCredential(options)
        await api.post(confirmPath, { password, credential })
      } else {
        await api.post(confirmPath, useCode ? { password, code } : { password })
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
  <p id="{id}-intro">{reason} {security === null ? '' : usePasskey ? t('reauthentication.intro-passkey') : useCode ? t('reauthentication.intro-code') : t('reauthentication.intro-password')}</p>
  <form onsubmit={onSubmit(confirm)}>
    <label>
      {t('reauthentication.password')}
      <input bind:this={passwordField} type="password" bind:value={password} required autocomplete="current-password" />
    </label>
    {#if !usePasskey && useCode}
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
