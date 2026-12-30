<script lang="ts">
  import { onMount } from 'svelte'
  import { apiPath, type ApiClient } from '../lib/api'
  import type { GrantSummary, ShareSummary } from '../lib/contracts'
  import { t } from '../lib/i18n.svelte'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'
  import GranteePicker from './GranteePicker.svelte'
  import { PendingQuestion } from '../lib/questions.svelte'
  import QuestionDialog from './QuestionDialog.svelte'

  type Target = { path: string } | { shareId: string }

  let { api, target, name, isOwner, onClose }: { api: ApiClient; target: Target; name: string; isOwner: boolean; onClose: () => void } = $props()

  let share = $state<ShareSummary | null>(null)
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

  const questions = new PendingQuestion()

  const nameOf = (grant: GrantSummary) => (grant.kind === 'group' ? t('share-panel.group-name', { name: grant.name }) : grant.name)

  function revoke(grant: GrantSummary) {
    const current = share
    if (current === null) {
      return
    }

    questions.ask({
      title: t('share-panel.remove-confirm', { person: nameOf(grant), name: current.name }),
      message: t('share-panel.remove-detail'),
      confirmLabel: t('share-panel.remove'),
      danger: true,
      run: () =>
        task.run(async () => {
          await api.delete(apiPath('shares', current.id, 'grants', grant.kind, grant.id))
          await load(current.id)
        }),
    })
  }

  function stopSharing() {
    const current = share
    if (current === null) {
      return
    }

    questions.ask({
      title: t('share-panel.stop-confirm', { name: current.name }),
      // Named one by one: an entry has a single share, so an old one cannot be stopped without the newer rights in it.
      message: current.grants.length === 0 ? t('share-panel.stop-detail-nobody') : t('share-panel.stop-detail', { people: current.grants.map(nameOf).join(', ') }),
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
  <h3>{t('share-panel.title', { name: share?.name ?? name })}</h3>
  <ErrorText message={task.error} />
  {#if share === null && task.busy}
    <p class="muted" role="status">{t('share-panel.loading')}</p>
  {/if}
  {#if share !== null}
    {#if share.grants.length === 0}
      <p class="muted">{t('share-panel.nobody')}</p>
    {:else}
      <table aria-label={t('share-panel.people')}>
        <tbody>
          {#each share.grants as grant (`${grant.kind}:${grant.id}`)}
            <tr>
              <td>{nameOf(grant)}</td>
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

    {@const id = share.id}
    <GranteePicker {api} grants={share.grants} ownerId={share.ownerId} {rights} onGive={(grantee, right) => api.put(apiPath('shares', id, 'grants'), { ...grantee, right })} onGiven={() => load(id)} />
  {/if}
  <div class="actions">
    {#if isOwner && share !== null}
      <button type="button" class="danger" onclick={stopSharing}>{t('share-panel.stop')}</button>
    {/if}
    <button type="button" class="secondary" onclick={onClose}>{t('share-panel.close')}</button>
  </div>
</section>

<QuestionDialog pending={questions} />

<style>
  .actions {
    margin-top: 16px;
    border-top: 1px solid var(--border);
    padding-top: 16px;
  }
</style>
