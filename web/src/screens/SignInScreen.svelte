<script lang="ts">
  import type { ApiClient } from '../lib/api'
  import type { SignInResponse } from '../lib/contracts'
  import { onSubmit } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { getPasskeyCredential, passkeysSupported } from '../lib/passkeys'
  import { Task } from '../lib/task.svelte'
  import ErrorText from '../components/ErrorText.svelte'

  let { api, onSignedIn }: { api: ApiClient; onSignedIn: () => Promise<void> } = $props()

  type Step = 'password' | 'second-factor' | 'recovery-code'

  let step = $state<Step>('password')
  let userName = $state('')
  let password = $state('')
  let code = $state('')
  let rememberMe = $state(false)
  const task = new Task()

  async function signInWithPassword() {
    let response: SignInResponse | undefined
    const accepted = await task.run(async () => {
      response = await api.post<SignInResponse>('/api/auth/sign-in', { userName, password, rememberMe })
    })
    if (!accepted) {
      return
    }

    password = ''
    if (response?.result === 'second-factor-required') {
      step = 'second-factor'
      return
    }

    await onSignedIn()
  }

  async function signInWithCode() {
    const path = step === 'recovery-code' ? '/api/auth/sign-in/recovery-code' : '/api/auth/sign-in/second-factor'
    const body = step === 'recovery-code' ? { code: code.trim() } : { code: code.replaceAll(' ', ''), rememberMe }
    if (await task.run(() => api.post(path, body))) {
      await onSignedIn()
    }
  }

  async function signInWithPasskey() {
    const signedIn = await task.run(async () => {
      const options = await api.post<unknown>('/api/auth/passkey/options')
      const credential = await getPasskeyCredential(options)
      await api.post('/api/auth/passkey/sign-in', { credential, rememberMe })
    })
    if (signedIn) {
      await onSignedIn()
    }
  }

  function restart() {
    step = 'password'
    code = ''
    task.error = ''
  }
</script>

<section class="card">
  <h2>{t('sign-in.title')}</h2>
  {#if step === 'password'}
    <form onsubmit={onSubmit(signInWithPassword)}>
      <label>{t('sign-in.user-name')} <input bind:value={userName} required autocomplete="username webauthn" /></label>
      <label>{t('sign-in.password')} <input type="password" bind:value={password} required autocomplete="current-password" /></label>
      <label class="check"><input type="checkbox" bind:checked={rememberMe} /> {t('sign-in.keep')}</label>
      <ErrorText message={task.error} />
      <div class="actions">
        <button disabled={task.busy}>{t('sign-in.submit')}</button>
        {#if passkeysSupported()}
          <button type="button" class="secondary" disabled={task.busy} onclick={signInWithPasskey}>{t('sign-in.passkey')}</button>
        {/if}
      </div>
    </form>
  {:else}
    <form onsubmit={onSubmit(signInWithCode)}>
      {#if step === 'second-factor'}
        <label>{t('sign-in.authenticator-code')} <input bind:value={code} required inputmode="numeric" autocomplete="one-time-code" /></label>
      {:else}
        <label>{t('sign-in.recovery-code')} <input bind:value={code} required autocomplete="off" /></label>
      {/if}
      <ErrorText message={task.error} />
      <div class="actions">
        <button disabled={task.busy}>{t('sign-in.continue')}</button>
        {#if step === 'second-factor'}
          <button type="button" class="secondary" onclick={() => (step = 'recovery-code')}>{t('sign-in.use-recovery')}</button>
        {/if}
        <button type="button" class="secondary" onclick={restart}>{t('sign-in.start-again')}</button>
      </div>
    </form>
  {/if}
</section>
