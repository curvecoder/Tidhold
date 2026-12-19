<script lang="ts">
  import { onMount } from 'svelte'
  import { ApiError, type ApiClient } from '../lib/api'
  import type { AccountLinkDetails } from '../lib/contracts'
  import { formatDateTime, onSubmit } from '../lib/forms'
  import { Task } from '../lib/task.svelte'
  import ErrorText from '../components/ErrorText.svelte'

  let { api, token }: { api: ApiClient; token: string } = $props()

  let details = $state<AccountLinkDetails | null>(null)
  let invalid = $state(false)
  let done = $state(false)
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
      task.error = 'The two passwords differ.'
      return
    }

    if (await task.run(() => api.post('/api/auth/link/password', { token, newPassword }))) {
      newPassword = confirmation = ''
      done = true
    }
  }
</script>

<section class="card">
  {#if invalid}
    <h2>Link not valid</h2>
    <p>This link is unknown, already used or expired. Ask an administrator for a new one.</p>
  {:else if done}
    <h2>Password saved</h2>
    <p>You can now <a href="#/sign-in">sign in</a> with your user name and new password.</p>
  {:else if details}
    <h2>{details.purpose === 'invitation' ? `Welcome, ${details.displayName}` : 'Choose a new password'}</h2>
    <p>
      User name: <strong>{details.userName}</strong>. This link is valid until {formatDateTime(details.expiresAt)} and works once.
    </p>
    <form onsubmit={onSubmit(submit)}>
      <input type="text" value={details.userName} autocomplete="username" hidden readonly />
      <label>New password <input type="password" bind:value={newPassword} required autocomplete="new-password" /></label>
      <label>Repeat the password <input type="password" bind:value={confirmation} required autocomplete="new-password" /></label>
      <ErrorText message={task.error} />
      <div class="actions"><button disabled={task.busy}>Save the password</button></div>
    </form>
  {:else}
    <ErrorText message={opening.error} />
    {#if !opening.error}
      <p class="muted">Opening the link…</p>
    {/if}
  {/if}
</section>
