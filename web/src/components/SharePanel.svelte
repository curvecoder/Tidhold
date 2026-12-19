<script lang="ts">
  import { onMount } from 'svelte'
  import { apiPath, type ApiClient } from '../lib/api'
  import type { DirectoryResult, GrantSummary, ShareSummary } from '../lib/contracts'
  import { onSubmit } from '../lib/forms'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'

  type Target = { path: string } | { shareId: string }

  let { api, target, isOwner, onClose }: { api: ApiClient; target: Target; isOwner: boolean; onClose: () => void } = $props()

  let share = $state<ShareSummary | null>(null)
  let query = $state('')
  let found = $state<DirectoryResult | null>(null)
  let chosen = $state('')
  let right = $state<GrantSummary['right']>('read')
  const task = new Task()

  const rights: { value: GrantSummary['right']; label: string }[] = [
    { value: 'read', label: 'Can view' },
    { value: 'write', label: 'Can edit' },
    { value: 'manage', label: 'Can edit and share' },
  ]

  async function load(id: string) {
    share = await api.get<ShareSummary>(apiPath('shares', id))
  }

  onMount(() => {
    void task.run(async () => {
      // Opening the panel on a folder of the home shares it; the same folder shared twice keeps one share.
      const id = 'shareId' in target ? target.shareId : (await api.post<{ id: string }>('/api/shares', { path: target.path })).id
      await load(id)
    })
  })

  async function search() {
    await task.run(async () => {
      found = await api.get<DirectoryResult>(`/api/directory?query=${encodeURIComponent(query.trim())}`)
      chosen = ''
    })
  }

  async function give() {
    const current = share
    const [kind, id] = chosen.split(':')
    if (current === null || id === undefined) {
      return
    }

    if (await task.run(() => api.put(apiPath('shares', current.id, 'grants'), { kind, id, right }))) {
      found = null
      query = ''
      await load(current.id)
    }
  }

  async function change(grant: GrantSummary, newRight: GrantSummary['right']) {
    const current = share
    if (current !== null) {
      await task.run(async () => {
        await api.put(apiPath('shares', current.id, 'grants'), { kind: grant.kind, id: grant.id, right: newRight })
        await load(current.id)
      })
    }
  }

  async function revoke(grant: GrantSummary) {
    const current = share
    if (current !== null) {
      await task.run(async () => {
        await api.delete(apiPath('shares', current.id, 'grants', grant.kind, grant.id))
        await load(current.id)
      })
    }
  }

  async function stopSharing() {
    const current = share
    if (current !== null && confirm(`Stop sharing ${current.name}? Everyone loses access; the files stay in your home.`)) {
      if (await task.run(() => api.delete(apiPath('shares', current.id)))) {
        onClose()
      }
    }
  }
</script>

<section class="card" aria-label="Sharing">
  <h3>Sharing {share?.name ?? ''}</h3>
  <ErrorText message={task.error} />
  {#if share !== null}
    {#if share.grants.length === 0}
      <p class="muted">Nobody else has access yet.</p>
    {:else}
      <table aria-label="People with access">
        <tbody>
          {#each share.grants as grant (`${grant.kind}:${grant.id}`)}
            <tr>
              <td>{grant.name}{grant.kind === 'group' ? ' (group)' : ''}</td>
              <td>
                <select aria-label={`Right of ${grant.name}`} value={grant.right} onchange={(event) => change(grant, event.currentTarget.value as GrantSummary['right'])}>
                  {#each rights as option (option.value)}
                    <option value={option.value}>{option.label}</option>
                  {/each}
                </select>
              </td>
              <td><button type="button" class="secondary" onclick={() => revoke(grant)} aria-label={`Remove ${grant.name}`}>Remove</button></td>
            </tr>
          {/each}
        </tbody>
      </table>
    {/if}

    <form class="inline" onsubmit={onSubmit(search)}>
      <label>
        Find a person or a group
        <input bind:value={query} required />
      </label>
      <button type="submit" class="secondary" disabled={task.busy}>Search</button>
    </form>
    {#if found !== null}
      {#if found.users.length + found.groups.length === 0}
        <p class="muted">Nobody matches.</p>
      {:else}
        <form class="inline" onsubmit={onSubmit(give)}>
          <label>
            Give access to
            <select bind:value={chosen} required>
              <option value="" disabled>Choose…</option>
              {#each found.users as user (user.id)}
                <option value={`user:${user.id}`}>{user.displayName}</option>
              {/each}
              {#each found.groups as group (group.id)}
                <option value={`group:${group.id}`}>{group.name} (group)</option>
              {/each}
            </select>
          </label>
          <label>
            Right to give
            <select bind:value={right}>
              {#each rights as option (option.value)}
                <option value={option.value}>{option.label}</option>
              {/each}
            </select>
          </label>
          <button type="submit" disabled={task.busy}>Give access</button>
        </form>
      {/if}
    {/if}
  {/if}
  <div class="actions">
    {#if isOwner && share !== null}
      <button type="button" class="danger" onclick={stopSharing}>Stop sharing</button>
    {/if}
    <button type="button" class="secondary" onclick={onClose}>Close</button>
  </div>
</section>
