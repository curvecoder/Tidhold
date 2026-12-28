<script lang="ts">
  import type { ApiClient } from '../lib/api'
  import type { AccountSecurity, AuthenticatorKey, RecoveryCodeList } from '../lib/contracts'
  import { onSubmit } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'

  let { api, security, onChanged }: { api: ApiClient; security: AccountSecurity; onChanged: () => Promise<void> } = $props()

  let key = $state<AuthenticatorKey | null>(null)
  let recoveryCodes = $state<string[]>([])
  let currentPassword = $state('')
  let code = $state('')
  const task = new Task()

  // Authenticator apps show the key in groups of four characters. The same grouping makes it easier to type by hand.
  const groupedKey = $derived(key?.sharedKey.match(/.{1,4}/g)?.join(' ') ?? '')

  async function requestKey() {
    await task.run(async () => {
      key = await api.post<AuthenticatorKey>('/api/account/authenticator/key')
    })
  }

  async function enable() {
    const enabled = await task.run(async () => {
      const list = await api.post<RecoveryCodeList>('/api/account/authenticator/enable', { currentPassword, code: code.replaceAll(' ', '') })
      recoveryCodes = list.recoveryCodes
    })
    if (enabled) {
      key = null
      currentPassword = code = ''
      await onChanged()
    }
  }

  async function disable() {
    if (await task.run(() => api.post('/api/account/authenticator/disable', { currentPassword }))) {
      currentPassword = ''
      recoveryCodes = []
      await onChanged()
    }
  }

  async function renewCodes() {
    const renewed = await task.run(async () => {
      recoveryCodes = (await api.post<RecoveryCodeList>('/api/account/recovery-codes', { currentPassword })).recoveryCodes
    })
    if (renewed) {
      currentPassword = ''
      await onChanged()
    }
  }
</script>

<section class="card">
  <h3>{t('authenticator.title')}</h3>
  {#if recoveryCodes.length > 0}
    <div role="status">
      <p>{t('authenticator.recovery-codes-intro')}</p>
      <ul class="codes" aria-label={t('authenticator.recovery-codes')}>
        {#each recoveryCodes as recoveryCode (recoveryCode)}
          <li><code>{recoveryCode}</code></li>
        {/each}
      </ul>
      <button type="button" class="secondary" onclick={() => (recoveryCodes = [])}>{t('authenticator.saved')}</button>
    </div>
  {/if}

  {#if security.twoFactorEnabled}
    <p>{t('authenticator.on-codes-left')} <strong>{security.recoveryCodesLeft}</strong>.</p>
    <!-- Two buttons act on this field: Enter must choose neither, and must not reload the page. -->
    <form onsubmit={(event) => event.preventDefault()}>
      <label>{t('authenticator.current-password')} <input type="password" bind:value={currentPassword} autocomplete="current-password" /></label>
      <ErrorText message={task.error} />
      <div class="actions">
        <button type="button" class="secondary" disabled={task.busy} onclick={renewCodes}>{t('authenticator.new-recovery-codes')}</button>
        <button type="button" class="danger" disabled={task.busy} onclick={disable}>{t('authenticator.turn-off')}</button>
      </div>
    </form>
  {:else if key}
    <p>{t('authenticator.add-key')}</p>
    <p><code data-testid="authenticator-key">{groupedKey}</code></p>
    {#if key.authenticatorUri.startsWith('otpauth://totp/')}
      <p><a href={key.authenticatorUri}>{t('authenticator.open-in-app')}</a></p>
    {/if}
    <form onsubmit={onSubmit(enable)}>
      <label>{t('authenticator.code-from-app')} <input bind:value={code} required inputmode="numeric" autocomplete="one-time-code" /></label>
      <label>{t('authenticator.current-password')} <input type="password" bind:value={currentPassword} autocomplete="current-password" /></label>
      <ErrorText message={task.error} />
      <div class="actions"><button disabled={task.busy}>{t('authenticator.turn-on')}</button></div>
    </form>
  {:else}
    <p>{t('authenticator.off')}</p>
    <ErrorText message={task.error} />
    <button type="button" disabled={task.busy} onclick={requestKey}>{t('authenticator.set-up')}</button>
  {/if}
</section>

<style>
  .codes {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(9rem, 1fr));
    gap: 0.25rem;
    padding-left: 1.25rem;
  }
</style>
