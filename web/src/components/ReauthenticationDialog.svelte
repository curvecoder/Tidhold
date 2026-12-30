<script lang="ts">
  import { onMount } from 'svelte'
  import type { ApiClient } from '../lib/api'
  import type { AccountSecurity } from '../lib/contracts'
  import { onSubmit } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { getPasskeyCredential, passkeysSupported } from '../lib/passkeys'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'

  let {
    api,
    onConfirmed,
    onCancel,
    confirmPath = '/api/admin/reauthentication',
    optionsPath = '/api/admin/reauthentication/passkey-options',
    reason = t('reauthentication.reason'),
    acceptsRecoveryCode = false,
  }: {
    api: ApiClient
    onConfirmed: () => void
    onCancel: () => void
    /** Route the password and the second factor are sent to. */
    confirmPath?: string
    optionsPath?: string
    /** Why they are asked for. */
    reason?: string
    /** Whether the route takes a recovery code in place of the authenticator app. */
    acceptsRecoveryCode?: boolean
  } = $props()

  type Method = 'password' | 'code' | 'passkey' | 'recovery'

  const id = $props.id()
  let dialog: HTMLDialogElement | undefined = $state()
  let passwordField: HTMLInputElement | undefined = $state()
  let security = $state<AccountSecurity | null>(null)
  let password = $state('')
  let code = $state('')
  let recoveryCode = $state('')
  // Outside administration, an account may have the password alone. Nothing more is asked for until this is known.
  let method = $state<Method>('password')
  let closed = false
  const task = new Task()

  const methods = $derived(security === null ? [] : methodsOf(security))

  function methodsOf(known: AccountSecurity): Method[] {
    const codes: Method[] = known.twoFactorEnabled ? ['code'] : []
    const passkeys: Method[] = known.passkeys.length > 0 && passkeysSupported() ? ['passkey'] : []
    const recovery: Method[] = acceptsRecoveryCode && known.twoFactorEnabled && known.recoveryCodesLeft > 0 ? ['recovery'] : []
    return [...codes, ...passkeys, ...recovery]
  }

  onMount(() => {
    // The button that opened the dialog gets the focus back, as with the other dialogs of the interface.
    const opener = document.activeElement instanceof HTMLElement ? document.activeElement : null
    dialog?.showModal()
    passwordField?.focus()
    void task.run(readSecurity)
    return () => {
      closed = true
      opener?.focus()
    }
  })

  async function readSecurity() {
    security = await api.get<AccountSecurity>('/api/account/security')
    method = methodsOf(security)[0] ?? 'password'
  }

  async function proof(): Promise<Record<string, unknown>> {
    switch (method) {
      case 'passkey':
        return { password, credential: await getPasskeyCredential(await api.post<unknown>(optionsPath)) }
      case 'code':
        return { password, code }
      case 'recovery':
        return { password, recoveryCode }
      default:
        return { password }
    }
  }

  async function confirm() {
    // The first reading failed: the second factor to ask for is not known yet.
    if (security === null && (!(await task.run(readSecurity)) || methods.length > 0)) {
      return
    }

    const confirmed = await task.run(async () => {
      await api.post(confirmPath, await proof())
    })
    // Cancelled while the server was checking: what waited for the answer must not go through.
    if (confirmed && !closed) {
      onConfirmed()
    }
  }

  function choose(other: Method) {
    method = other
    task.error = ''
    passwordField?.focus()
  }
</script>

<!-- Escape closes the native dialog itself, and its close event is the cancellation. -->
<dialog bind:this={dialog} class="reauthentication" aria-labelledby="{id}-title" aria-describedby="{id}-intro" onclose={onCancel}>
  <h2 id="{id}-title">{t('reauthentication.title')}</h2>
  <p id="{id}-intro">{reason} {security === null ? '' : t(`reauthentication.intro-${method}`)}</p>
  <form onsubmit={onSubmit(confirm)}>
    <label>
      {t('reauthentication.password')}
      <input bind:this={passwordField} type="password" bind:value={password} required autocomplete="current-password" />
    </label>
    {#if method === 'code'}
      <label>
        {t('reauthentication.code')}
        <input bind:value={code} required inputmode="numeric" autocomplete="one-time-code" />
      </label>
    {/if}
    {#if method === 'recovery'}
      <label>
        {t('reauthentication.recovery')}
        <input bind:value={recoveryCode} required autocomplete="off" />
      </label>
    {/if}
    {#each methods.filter((other) => other !== method) as other (other)}
      <button type="button" class="secondary" disabled={task.busy} onclick={() => choose(other)}>{t(`reauthentication.use-${other}`)}</button>
    {/each}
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
