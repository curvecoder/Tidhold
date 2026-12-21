<script lang="ts">
  import { onMount } from 'svelte'
  import { apiPath, type ApiClient } from '../lib/api'
  import type { GroupSummary, UserSummary } from '../lib/contracts'
  import { onSubmit } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { Task } from '../lib/task.svelte'
  import ConfirmDialog from './ConfirmDialog.svelte'
  import ErrorText from './ErrorText.svelte'

  let { api }: { api: ApiClient } = $props()

  let users = $state<UserSummary[]>([])

  let groups = $state<GroupSummary[]>([])
  let newName = $state('')
  let renaming = $state<{ id: string; name: string } | null>(null)
  let chosenMember = $state<Record<string, string>>({})
  let deleting = $state<GroupSummary | null>(null)
  const task = new Task()

  async function load() {
    ;[groups, users] = await Promise.all([api.get<GroupSummary[]>('/api/admin/groups'), api.get<UserSummary[]>('/api/admin/users')])
  }

  function act(work: () => Promise<unknown>) {
    return task.run(async () => {
      await work()
      await load()
    })
  }

  async function create() {
    if (await act(() => api.post('/api/admin/groups', { name: newName }))) {
      newName = ''
    }
  }

  async function rename() {
    const target = renaming
    if (target !== null && (await act(() => api.post(apiPath('admin', 'groups', target.id, 'rename'), { name: target.name })))) {
      renaming = null
    }
  }

  async function remove() {
    const group = deleting
    if (group !== null) {
      await act(() => api.delete(apiPath('admin', 'groups', group.id)))
      deleting = null
    }
  }

  async function addMember(group: GroupSummary) {
    const userId = chosenMember[group.id]
    if (userId) {
      await act(() => api.put(apiPath('admin', 'groups', group.id, 'members', userId)))
      chosenMember[group.id] = ''
    }
  }

  function candidates(group: GroupSummary): UserSummary[] {
    return users.filter((user) => !group.members.some((member) => member.id === user.id))
  }

  onMount(() => {
    void task.run(load)
  })
</script>

<section class="card">
  <h3>{t('groups.new-title')}</h3>
  <form class="inline" onsubmit={onSubmit(create)}>
    <label>{t('groups.name')} <input bind:value={newName} required autocomplete="off" /></label>
    <button disabled={task.busy}>{t('groups.create')}</button>
  </form>
</section>

<ErrorText message={task.error} />
{#each groups as group (group.id)}
  <section class="card" aria-label={t('groups.group-label', { name: group.name })}>
    {#if renaming?.id === group.id}
      <form class="inline" onsubmit={onSubmit(rename)}>
        <label>{t('groups.new-name')} <input bind:value={renaming.name} required /></label>
        <button disabled={task.busy}>{t('groups.save')}</button>
        <button type="button" class="secondary" onclick={() => (renaming = null)}>{t('groups.cancel')}</button>
      </form>
    {:else}
      <h3>{group.name}</h3>
      <div class="actions">
        <button type="button" class="secondary" onclick={() => (renaming = { id: group.id, name: group.name })}>{t('groups.rename')}</button>
        <button type="button" class="danger" disabled={task.busy} onclick={() => (deleting = group)}>{t('groups.delete')}</button>
      </div>
    {/if}
    <ul>
      {#each group.members as member (member.id)}
        <li>
          {member.displayName} <span class="muted">({member.userName})</span>
          <button type="button" class="secondary" disabled={task.busy} onclick={() => act(() => api.delete(apiPath('admin', 'groups', group.id, 'members', member.id)))}>{t('groups.remove')}</button>
        </li>
      {:else}
        <li class="muted">{t('groups.no-members')}</li>
      {/each}
    </ul>
    {#if candidates(group).length > 0}
      <form class="inline" onsubmit={onSubmit(() => addMember(group))}>
        <label>
          {t('groups.add-member')}
          <select bind:value={chosenMember[group.id]} required>
            <option value="">{t('groups.choose-user')}</option>
            {#each candidates(group) as user (user.id)}
              <option value={user.id}>{user.displayName} ({user.userName})</option>
            {/each}
          </select>
        </label>
        <button disabled={task.busy}>{t('groups.add')}</button>
      </form>
    {/if}
  </section>
{/each}

{#if deleting}
  <ConfirmDialog
    title={t('groups.delete-confirm', { name: deleting.name })}
    message={t('groups.delete-detail')}
    confirmLabel={t('groups.delete')}
    danger
    busy={task.busy}
    onConfirm={remove}
    onCancel={() => (deleting = null)}
  />
{/if}
