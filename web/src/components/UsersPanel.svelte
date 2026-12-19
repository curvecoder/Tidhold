<script lang="ts">
  import { onMount } from 'svelte'
  import { apiPath, type ApiClient } from '../lib/api'
  import type { CreatedUser, IssuedAccountLink, UserSummary } from '../lib/contracts'
  import { formatDateTime, onSubmit } from '../lib/forms'
  import { accountLinkUrl } from '../lib/router'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'
  import LinkBox from './LinkBox.svelte'

  let { api }: { api: ApiClient } = $props()

  let users = $state<UserSummary[]>([])
  let userName = $state('')
  let displayName = $state('')
  let isAdministrator = $state(false)
  let issued = $state<{ label: string; link: IssuedAccountLink } | null>(null)
  const creating = new Task()
  const acting = new Task()

  async function load() {
    users = await api.get<UserSummary[]>('/api/admin/users')
  }

  async function create() {
    const created = await creating.run(async () => {
      const result = await api.post<CreatedUser>('/api/admin/users', { userName, displayName, isAdministrator })
      issued = { label: `Invitation link for ${result.user.userName}`, link: result.link }
    })
    if (created) {
      userName = displayName = ''
      isAdministrator = false
      await acting.run(load)
    }
  }

  async function issueResetLink(user: UserSummary) {
    await acting.run(async () => {
      const link = await api.post<IssuedAccountLink>(apiPath('admin', 'users', user.id, 'reset-link'))
      issued = { label: `Password reset link for ${user.userName}`, link }
    })
  }

  async function change(user: UserSummary, action: string, question: string) {
    if (confirm(question)) {
      await acting.run(async () => {
        await api.post(apiPath('admin', 'users', user.id, ...action.split('/')))
        await load()
      })
    }
  }

  function status(user: UserSummary): string {
    if (user.isDisabled) {
      return 'Disabled'
    }

    if (user.invitationPending) {
      return 'Invited'
    }

    return user.lockedUntil === null ? 'Active' : `Locked until ${formatDateTime(user.lockedUntil)}`
  }

  onMount(() => {
    void acting.run(load)
  })
</script>

<section class="card">
  <h3>New user</h3>
  <form class="inline" onsubmit={onSubmit(create)}>
    <label>User name <input bind:value={userName} required autocomplete="off" /></label>
    <label>Display name <input bind:value={displayName} required autocomplete="off" /></label>
    <label class="check"><input type="checkbox" bind:checked={isAdministrator} /> Administrator</label>
    <button disabled={creating.busy}>Create and get an invitation link</button>
  </form>
  <ErrorText message={creating.error} />
  {#if issued}
    <LinkBox label={issued.label} url={accountLinkUrl(location.origin, issued.link.token)} expiresAt={issued.link.expiresAt} />
  {/if}
</section>

<section class="card">
  <h3>Users</h3>
  <ErrorText message={acting.error} />
  <table>
    <thead><tr><th>User</th><th>Status</th><th>Second factors</th><th>Actions</th></tr></thead>
    <tbody>
      {#each users as user (user.id)}
        <tr>
          <td>
            <strong>{user.displayName}</strong><br /><span class="muted">{user.userName}</span>
            {#if user.isAdministrator}<br /><span class="muted">Administrator</span>{/if}
          </td>
          <td>{status(user)}</td>
          <td>{[user.twoFactorEnabled ? 'Authenticator app' : '', user.passkeyCount > 0 ? `${user.passkeyCount} passkey(s)` : ''].filter(Boolean).join(', ') || 'None'}</td>
          <td class="actions">
            <button type="button" class="secondary" disabled={acting.busy} onclick={() => issueResetLink(user)}>Reset link</button>
            {#if user.isDisabled}
              <button type="button" class="secondary" disabled={acting.busy} onclick={() => change(user, 'enable', `Enable ${user.userName}?`)}>Enable</button>
            {:else}
              <button type="button" class="danger" disabled={acting.busy} onclick={() => change(user, 'disable', `Disable ${user.userName}? Their sessions end now.`)}>Disable</button>
            {/if}
            {#if user.isAdministrator}
              <button type="button" class="secondary" disabled={acting.busy} onclick={() => change(user, 'administrator/revoke', `Remove the administrator role from ${user.userName}?`)}>Revoke administrator</button>
            {:else}
              <button type="button" class="secondary" disabled={acting.busy} onclick={() => change(user, 'administrator/grant', `Make ${user.userName} an administrator?`)}>Make administrator</button>
            {/if}
            {#if user.twoFactorEnabled || user.passkeyCount > 0}
              <button type="button" class="danger" disabled={acting.busy} onclick={() => change(user, 'second-factors/reset', `Remove every second factor of ${user.userName}?`)}>Reset second factors</button>
            {/if}
          </td>
        </tr>
      {/each}
    </tbody>
  </table>
</section>
