<script lang="ts">
  import { apiPath, type ApiClient } from '../lib/api'
  import type { AccountSecurity } from '../lib/contracts'
  import { formatDateTime, onSubmit } from '../lib/forms'
  import { createPasskeyCredential, passkeysSupported } from '../lib/passkeys'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'

  let { api, security, onChanged }: { api: ApiClient; security: AccountSecurity; onChanged: () => Promise<void> } = $props()

  let name = $state('')
  let currentPassword = $state('')
  const task = new Task()

  async function add() {
    const added = await task.run(async () => {
      const options = await api.post<unknown>('/api/account/passkeys/options')
      const credential = await createPasskeyCredential(options)
      await api.post('/api/account/passkeys', { credential, name: name.trim(), currentPassword })
    })
    if (added) {
      name = currentPassword = ''
      await onChanged()
    }
  }

  async function remove(id: string, label: string) {
    if (confirm(`Remove the passkey "${label}"?`) && (await task.run(() => api.delete(apiPath('account', 'passkeys', id))))) {
      await onChanged()
    }
  }
</script>

<section class="card">
  <h3>Passkeys</h3>
  <p class="muted">A passkey signs you in with your fingerprint, face or device PIN, and counts as two factors.</p>
  {#if security.passkeys.length > 0}
    <table>
      <thead><tr><th>Name</th><th>Added</th><th></th></tr></thead>
      <tbody>
        {#each security.passkeys as passkey (passkey.id)}
          <tr>
            <td>{passkey.name ?? 'Unnamed'}</td>
            <td>{formatDateTime(passkey.createdAt)}</td>
            <td>
              <button type="button" class="danger" disabled={task.busy} onclick={() => remove(passkey.id, passkey.name ?? 'Unnamed')}>Remove</button>
            </td>
          </tr>
        {/each}
      </tbody>
    </table>
  {/if}
  {#if passkeysSupported()}
    <form onsubmit={onSubmit(add)}>
      <label>Passkey name <input bind:value={name} required placeholder="Phone, laptop…" /></label>
      <label>Current password <input type="password" bind:value={currentPassword} required autocomplete="current-password" /></label>
      <ErrorText message={task.error} />
      <div class="actions"><button disabled={task.busy}>Add a passkey</button></div>
    </form>
  {:else}
    <p>This browser cannot create passkeys.</p>
  {/if}
</section>
