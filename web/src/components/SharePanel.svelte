<script lang="ts">
  import { onMount } from 'svelte'
  import { apiPath, type ApiClient } from '../lib/api'
  import type { DirectoryResult, GrantSummary, ShareSummary } from '../lib/contracts'
  import { onSubmit } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'
  import { PendingQuestion } from '../lib/questions.svelte'
  import QuestionDialog from './QuestionDialog.svelte'

  type Target = { path: string } | { shareId: string }

  let { api, target, isOwner, onClose }: { api: ApiClient; target: Target; isOwner: boolean; onClose: () => void } = $props()

  let share = $state<ShareSummary | null>(null)
  let query = $state('')
  let found = $state<DirectoryResult | null>(null)
  let chosen = $state('')
  let right = $state<GrantSummary['right']>('read')
  const task = new Task()

  const rights: { value: GrantSummary['right']; label: string }[] = [
    { value: 'read', label: 'share-panel.right.read' },
    { value: 'write', label: 'share-panel.right.write' },
    { value: 'manage', label: 'share-panel.right.manage' },
  ]

  async function load(id: string) {
    share = await api.get<ShareSummary>(apiPath('shares', id))
  }

  onMount(() => {
    void task.run(async () => {
      // Opening the panel on a folder of the home shares it. The same folder shared twice keeps one share.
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

  async function change(grant: GrantSummary, choice: HTMLSelectElement) {
    const newRight = choice.value as GrantSummary['right']
    const current = share
    if (current !== null) {
      const changed = await task.run(async () => {
        await api.put(apiPath('shares', current.id, 'grants'), { kind: grant.kind, id: grant.id, right: newRight })
      })
      if (changed) {
        await task.run(() => load(current.id))
      } else {
        // The right in force, not the one refused.
        choice.value = grant.right
      }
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

  const questions = new PendingQuestion()

  function stopSharing() {
    const current = share
    if (current === null) {
      return
    }

    questions.ask({
      title: t('share-panel.stop-confirm', { name: current.name }),
      message: t('share-panel.stop-detail'),
      confirmLabel: t('share-panel.stop'),
      danger: true,
      run: async () => {
        if (await task.run(() => api.delete(apiPath('shares', current.id)))) {
          onClose()
        }
      },
    })
  }
</script>

<section class="card" aria-label={t('share-panel.label')}>
  <h3>{t('share-panel.title', { name: share?.name ?? '' })}</h3>
  <ErrorText message={task.error} />
  {#if share !== null}
    {#if share.grants.length === 0}
      <p class="muted">{t('share-panel.nobody')}</p>
    {:else}
      <table aria-label={t('share-panel.people')}>
        <tbody>
          {#each share.grants as grant (`${grant.kind}:${grant.id}`)}
            <tr>
              <td>{grant.kind === 'group' ? t('share-panel.group-name', { name: grant.name }) : grant.name}</td>
              <td>
                <select aria-label={t('share-panel.right-of', { name: grant.name })} value={grant.right} onchange={(event) => change(grant, event.currentTarget)}>
                  {#each rights as option (option.value)}
                    <option value={option.value}>{t(option.label)}</option>
                  {/each}
                </select>
              </td>
              <td><button type="button" class="secondary" onclick={() => revoke(grant)} aria-label={t('share-panel.remove-label', { name: grant.name })}>{t('share-panel.remove')}</button></td>
            </tr>
          {/each}
        </tbody>
      </table>
    {/if}

    <form class="inline" onsubmit={onSubmit(search)}>
      <label>
        {t('share-panel.find')}
        <input bind:value={query} required />
      </label>
      <button type="submit" class="secondary" disabled={task.busy}>{t('share-panel.search')}</button>
    </form>
    {#if found !== null}
      {#if found.users.length + found.groups.length === 0}
        <p class="muted">{t('share-panel.no-match')}</p>
      {:else}
        <form class="inline" onsubmit={onSubmit(give)}>
          <label>
            {t('share-panel.give-access-to')}
            <select bind:value={chosen} required>
              <option value="" disabled>{t('share-panel.choose')}</option>
              {#each found.users as user (user.id)}
                <option value={`user:${user.id}`}>{user.displayName}</option>
              {/each}
              {#each found.groups as group (group.id)}
                <option value={`group:${group.id}`}>{t('share-panel.group-name', { name: group.name })}</option>
              {/each}
            </select>
          </label>
          <label>
            {t('share-panel.right-to-give')}
            <select bind:value={right}>
              {#each rights as option (option.value)}
                <option value={option.value}>{t(option.label)}</option>
              {/each}
            </select>
          </label>
          <button type="submit" disabled={task.busy}>{t('share-panel.give-access')}</button>
        </form>
      {/if}
    {/if}
  {/if}
  <div class="actions">
    {#if isOwner && share !== null}
      <button type="button" class="danger" onclick={stopSharing}>{t('share-panel.stop')}</button>
    {/if}
    <button type="button" class="secondary" onclick={onClose}>{t('share-panel.close')}</button>
  </div>
</section>

<QuestionDialog pending={questions} />
