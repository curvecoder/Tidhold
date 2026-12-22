<script lang="ts">
  import { onMount } from 'svelte'
  import { ApiError, type ApiClient } from '../lib/api'
  import { accountLinkTitle } from '../lib/accountlinks'
  import type { AccountLinkDetails } from '../lib/contracts'
  import { formatDateTime, onSubmit } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { Task } from '../lib/task.svelte'
  import ErrorText from '../components/ErrorText.svelte'

  let { api, token }: { api: ApiClient; token: string } = $props()

  let details = $state<AccountLinkDetails | null>(null)
  let invalid = $state(false)
  let done = $state(false)
  let recovered = $state(false)
  let newPassword = $state('')
  let confirmation = $state('')
  const opening = new Task()
  const task = new Task()

  onMount(() => {
    // The token is a credential until it is used: it leaves the address bar and the browser history (synced history included)
    // and stays only in this screen. A reload then shows the start page instead of the link.
    history.replaceState(null, '', '#/')
    void opening.run(async () => {
      try {
        details = await api.post<AccountLinkDetails>('/api/auth/link', { token })
      } catch (error) {
        // The server answers 404 alike for an unknown, used or expired link, so that a link cannot be probed.
        if (error instanceof ApiError && error.status === 404) {
          invalid = true
          return
        }

        throw error
      }
    })
  })

  async function submit() {
    if (newPassword !== confirmation) {
      task.error = t('link-screen.mismatch')
      return
    }

    if (await task.run(() => api.post('/api/auth/link/password', { token, newPassword }))) {
      newPassword = confirmation = ''
      recovered = details?.purpose === 'administrator-recovery'
      done = true
    }
  }
</script>

<section class="card">
  {#if invalid}
    <h2>{t('link-screen.invalid-title')}</h2>
    <p>{t('link-screen.invalid')}</p>
  {:else if done}
    <h2>{t('link-screen.saved-title')}</h2>
    <p>{t('link-screen.saved-before')} <a href="#/sign-in">{t('link-screen.saved-link')}</a> {t('link-screen.saved-after')}</p>
    {#if recovered}
      <p>{t('link-screen.recovery-note')}</p>
    {/if}
  {:else if details}
    <h2>{accountLinkTitle(details, t)}</h2>
    <p>
      {t('link-screen.user-name')} <strong>{details.userName}</strong>. {t('link-screen.valid-until', { date: formatDateTime(details.expiresAt) })}
    </p>
    <form onsubmit={onSubmit(submit)}>
      <input type="text" value={details.userName} autocomplete="username" hidden readonly />
      <label>{t('link-screen.new-password')} <input type="password" bind:value={newPassword} required autocomplete="new-password" /></label>
      <label>{t('link-screen.repeat')} <input type="password" bind:value={confirmation} required autocomplete="new-password" /></label>
      <ErrorText message={task.error} />
      <div class="actions"><button disabled={task.busy}>{t('link-screen.save')}</button></div>
    </form>
  {:else}
    <ErrorText message={opening.error} />
    {#if !opening.error}
      <p class="muted">{t('link-screen.opening')}</p>
    {/if}
  {/if}
</section>
