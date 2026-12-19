<script lang="ts">
  import type { ApiClient } from '../lib/api'
  import { onSubmit } from '../lib/forms'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'

  let { api, onSessionChanged }: { api: ApiClient; onSessionChanged: () => Promise<void> } = $props()

  let currentPassword = $state('')
  let newPassword = $state('')
  let confirmation = $state('')
  let saved = $state(false)
  const task = new Task()
  const everywhere = new Task()

  async function submit() {
    saved = false
    if (newPassword !== confirmation) {
      task.error = 'The two new passwords differ.'
      return
    }

    if (await task.run(() => api.post('/api/account/password', { currentPassword, newPassword }))) {
      currentPassword = newPassword = confirmation = ''
      saved = true
      await onSessionChanged()
    }
  }

  async function signOutEverywhere() {
    if (confirm('Sign out on every device, this one included?') && (await everywhere.run(() => api.post('/api/account/sign-out-everywhere')))) {
      await onSessionChanged()
    }
  }
</script>

<section class="card">
  <h3>Password</h3>
  <form onsubmit={onSubmit(submit)}>
    <label>Current password <input type="password" bind:value={currentPassword} required autocomplete="current-password" /></label>
    <label>New password <input type="password" bind:value={newPassword} required autocomplete="new-password" /></label>
    <label>Repeat the new password <input type="password" bind:value={confirmation} required autocomplete="new-password" /></label>
    <ErrorText message={task.error} />
    {#if saved}
      <p role="status">Password changed. Your other devices were signed out.</p>
    {/if}
    <div class="actions"><button disabled={task.busy}>Change the password</button></div>
  </form>
  <h3 class="spaced">Sessions</h3>
  <ErrorText message={everywhere.error} />
  <button type="button" class="danger" disabled={everywhere.busy} onclick={signOutEverywhere}>Sign out everywhere</button>
</section>

<style>
  .spaced {
    margin-top: 1.5rem;
  }
</style>
