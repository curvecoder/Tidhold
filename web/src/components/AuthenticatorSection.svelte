<script lang="ts">
  import type { ApiClient } from '../lib/api'
  import type { AccountSecurity, AuthenticatorKey, RecoveryCodeList } from '../lib/contracts'
  import { onSubmit } from '../lib/forms'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'

  let { api, security, onChanged }: { api: ApiClient; security: AccountSecurity; onChanged: () => Promise<void> } = $props()

  let key = $state<AuthenticatorKey | null>(null)
  let recoveryCodes = $state<string[]>([])
  let currentPassword = $state('')
  let code = $state('')
  const task = new Task()

  // Authenticator apps show the key in groups of four characters; the same grouping makes it easier to type by hand.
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
  <h3>Authenticator app</h3>
  {#if recoveryCodes.length > 0}
    <div role="status">
      <p>Keep these recovery codes somewhere safe. Each one signs you in once if you lose your phone; they are shown only now.</p>
      <ul class="codes" aria-label="Recovery codes">
        {#each recoveryCodes as recoveryCode (recoveryCode)}
          <li><code>{recoveryCode}</code></li>
        {/each}
      </ul>
      <button type="button" class="secondary" onclick={() => (recoveryCodes = [])}>I saved them</button>
    </div>
  {/if}

  {#if security.twoFactorEnabled}
    <p>On. Recovery codes left: <strong>{security.recoveryCodesLeft}</strong>.</p>
    <form>
      <label>Current password <input type="password" bind:value={currentPassword} autocomplete="current-password" /></label>
      <ErrorText message={task.error} />
      <div class="actions">
        <button type="button" class="secondary" disabled={task.busy} onclick={renewCodes}>New recovery codes</button>
        <button type="button" class="danger" disabled={task.busy} onclick={disable}>Turn off</button>
      </div>
    </form>
  {:else if key}
    <p>Add this key in your authenticator app, or open the link on your phone, then type the code the app shows.</p>
    <p><code data-testid="authenticator-key">{groupedKey}</code></p>
    {#if key.authenticatorUri.startsWith('otpauth://totp/')}
      <p><a href={key.authenticatorUri}>Open in an authenticator app</a></p>
    {/if}
    <form onsubmit={onSubmit(enable)}>
      <label>Code from the app <input bind:value={code} required inputmode="numeric" autocomplete="one-time-code" /></label>
      <label>Current password <input type="password" bind:value={currentPassword} autocomplete="current-password" /></label>
      <ErrorText message={task.error} />
      <div class="actions"><button disabled={task.busy}>Turn on</button></div>
    </form>
  {:else}
    <p>Off. An authenticator app asks for a code from your phone after your password.</p>
    <ErrorText message={task.error} />
    <button type="button" disabled={task.busy} onclick={requestKey}>Set up an authenticator app</button>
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
