<script lang="ts">
  import { onMount } from 'svelte'
  import { apiPath, type ApiClient } from '../lib/api'
  import type { LinkLimits, LinkOverview, LinkOverviewEntry } from '../lib/contracts'
  import { formatDateTime, onSubmit } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { kindOf } from '../lib/kinds'
  import { linkUseText } from '../lib/links'
  import {
    expiryDateBounds,
    expiryOnDate,
    filterLinks,
    linkState,
    proposedExpiryDate,
    sortLinks,
    targetFolder,
    type LinkFilter,
    type LinkState,
  } from '../lib/publiclinks'
  import { hrefOf } from '../lib/router'
  import { Task } from '../lib/task.svelte'
  import ErrorText from '../components/ErrorText.svelte'
  import KindIcon from '../components/KindIcon.svelte'
  import { PendingQuestion } from '../lib/questions.svelte'
  import QuestionDialog from '../components/QuestionDialog.svelte'

  let { api }: { api: ApiClient } = $props()

  let overview = $state<LinkOverview | null>(null)
  let limits = $state<LinkLimits | null>(null)
  let filter = $state<LinkFilter>('all')
  let extendingId = $state<string | null>(null)
  let extendDate = $state('')
  const loading = new Task()
  // Apart from the reading: the list is read again after an action, which must not clear why the action was refused.
  const acting = new Task()
  const questions = new PendingQuestion()

  const shown = $derived(overview === null ? [] : filterLinks(sortLinks(overview.links), filter))
  const bounds = $derived(limits === null ? null : expiryDateBounds(new Date(), limits.maximumDays))
  const stateLabels: Record<LinkState, string> = { active: 'public-links.state.active', 'used-up': 'public-links.state.used-up', expired: 'public-links.state.expired' }

  async function load() {
    await loading.run(async () => {
      ;[overview, limits] = await Promise.all([api.get<LinkOverview>('/api/links/overview'), api.get<LinkLimits>('/api/links/limits')])
    })
  }

  function startExtending(link: LinkOverviewEntry) {
    if (limits !== null) {
      extendDate = proposedExpiryDate(link.expiresAt, new Date(), limits.defaultDays, limits.maximumDays)
      extendingId = link.id
    }
  }

  async function extend() {
    if (extendingId === null || limits === null) {
      return
    }

    const expiresAt = expiryOnDate(extendDate, new Date(), limits.maximumDays)
    if (expiresAt === null) {
      acting.error = t('public-links.extend-out-of-range', { days: limits.maximumDays })
      return
    }

    const id = extendingId
    await acting.run(async () => {
      await api.put(`${apiPath('links', id)}/expiry`, { expiresAt })
      extendingId = null
    })
    await load()
  }

  function remove(link: LinkOverviewEntry) {
    questions.ask({
      title: t('public-links.delete-confirm', { name: link.name }),
      message: t(link.expired ? 'public-links.delete-detail-expired' : 'public-links.delete-detail'),
      confirmLabel: t('public-links.delete'),
      danger: true,
      run: async () => {
        await acting.run(() => api.delete(apiPath('links', link.id)))
        await load()
      },
    })
  }

  onMount(() => {
    void load()
  })
</script>

<div class="toolbar">
  <h2>{t('public-links.title')}</h2>
  {#if overview !== null && overview.links.length > 0}
    <label class="filter">
      {t('public-links.show')}
      <select bind:value={filter}>
        <option value="all">{t('public-links.filter.all')}</option>
        <option value="working">{t('public-links.filter.working')}</option>
        <option value="expired">{t('public-links.filter.expired')}</option>
      </select>
    </label>
  {/if}
</div>
<ErrorText message={acting.error} />
<ErrorText message={loading.error} />

{#if overview !== null}
  <p class="muted">{t('public-links.intro')}</p>
  <p class="muted">{t('public-links.address-once')}</p>
  {#if overview.suspended}
    <p class="notice warning" role="status">{t('public-links.suspended')}</p>
  {/if}
  {#if overview.truncated}
    <p class="notice" role="status">{t('public-links.truncated', { count: overview.links.length })}</p>
  {/if}

  {#if overview.links.length === 0}
    <p class="muted">{t('public-links.none')}</p>
  {:else if shown.length === 0}
    <p class="muted">{t('public-links.none-shown')}</p>
  {:else}
    <table class="links" aria-label={t('public-links.title')}>
      <thead>
        <tr>
          <th scope="col">{t('public-links.column.target')}</th>
          <th scope="col">{t('public-links.column.kind')}</th>
          <th scope="col">{t('public-links.column.created')}</th>
          <th scope="col">{t('public-links.column.expires')}</th>
          <th scope="col">{t('public-links.column.password')}</th>
          <th scope="col">{t('public-links.column.use')}</th>
          <th scope="col">{t('public-links.column.state')}</th>
          <th scope="col"><span class="visually-hidden">{t('public-links.column.actions')}</span></th>
        </tr>
      </thead>
      <tbody>
        {#each shown as link (link.id)}
          {@const state = linkState(link)}
          <tr data-state={state}>
            <td class="target">
              <a href={hrefOf({ name: 'files', path: targetFolder(link) })} aria-label={t('public-links.open-folder', { name: link.name })}>
                <KindIcon kind={kindOf(link.name, link.isFolder)} size={20} />
                <span class="name">{link.name}</span>
              </a>
              <span class="path">{link.path}{link.isFolder ? '/' : ''}</span>
            </td>
            <td><span class="cell-label">{t('public-links.column.kind')}</span>{t(link.isDrop ? 'public-links.kind.drop' : 'public-links.kind.share')}</td>
            <td><span class="cell-label">{t('public-links.column.created')}</span>{formatDateTime(link.createdAt)}</td>
            <td class="expiry"><span class="cell-label">{t('public-links.column.expires')}</span>{formatDateTime(link.expiresAt)}</td>
            <td><span class="cell-label">{t('public-links.column.password')}</span>{t(link.hasPassword ? 'public-links.password.yes' : 'public-links.password.no')}</td>
            <td><span class="cell-label">{t('public-links.column.use')}</span>{linkUseText(link)}</td>
            <td><span class="cell-label">{t('public-links.column.state')}</span><span class="state" data-state={state}>{t(stateLabels[state])}</span></td>
            <td>
              <div class="actions">
                <button type="button" class="secondary" onclick={() => startExtending(link)} aria-label={t('public-links.extend-label', { name: link.name })}>
                  {t('public-links.extend')}
                </button>
                <button type="button" class="danger" onclick={() => remove(link)} aria-label={t('public-links.delete-label', { name: link.name })}>{t('public-links.delete')}</button>
              </div>
            </td>
          </tr>
          {#if extendingId === link.id && bounds !== null}
            <tr class="editor">
              <td colspan="8">
                <form onsubmit={onSubmit(extend)} aria-label={t('public-links.extend-form', { name: link.name })}>
                  <label>
                    {t('public-links.new-expiry')}
                    <input type="date" bind:value={extendDate} min={bounds.min} max={bounds.max} required />
                  </label>
                  <p class="muted hint">{t('public-links.extend-hint', { days: limits?.maximumDays ?? 0 })}</p>
                  <div class="actions">
                    <button type="submit" disabled={loading.busy}>{t('public-links.save')}</button>
                    <button type="button" class="secondary" onclick={() => (extendingId = null)}>{t('public-links.cancel')}</button>
                  </div>
                </form>
              </td>
            </tr>
          {/if}
        {/each}
      </tbody>
    </table>
  {/if}
{/if}

<QuestionDialog pending={questions} />

<style>
  .toolbar {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    justify-content: space-between;
    gap: 8px;
  }

  .filter {
    display: inline-flex;
    align-items: center;
    gap: 8px;
  }

  .target a {
    display: inline-flex;
    align-items: center;
    gap: 10px;
    color: inherit;
  }

  .path {
    display: block;
    margin-top: 2px;
    color: var(--muted);
    font-size: 12px;
    overflow-wrap: anywhere;
  }

  .cell-label {
    display: none;
  }

  .state {
    display: inline-block;
    border-radius: 10px;
    padding: 0 8px;
    font-size: 12px;
    line-height: 20px;
    background: var(--accent-soft);
    white-space: nowrap;
  }

  .state[data-state='expired'] {
    background: var(--sunken);
    color: var(--muted);
  }

  .state[data-state='used-up'] {
    background: var(--danger-soft);
  }

  tr[data-state='expired'] .expiry {
    color: var(--muted);
  }

  td .actions {
    justify-content: flex-end;
  }

  .editor form {
    display: flex;
    flex-wrap: wrap;
    align-items: flex-end;
    gap: 12px;
  }

  .editor .hint {
    flex-basis: 100%;
    margin: 0;
    order: 2;
  }

  .notice {
    padding: 8px 12px;
    border-radius: var(--radius-control);
    background: var(--accent-soft);
  }

  .notice.warning {
    background: var(--danger-soft);
  }

  /* Phones: each link becomes a card, each value under its own label. */
  @media (max-width: 40rem) {
    table.links,
    table.links tbody,
    table.links tr,
    table.links td {
      display: block;
    }

    table.links thead {
      position: absolute;
      width: 1px;
      height: 1px;
      overflow: hidden;
      clip-path: inset(50%);
    }

    table.links tr {
      margin-bottom: 12px;
      padding: 12px;
      border: 1px solid var(--border);
      border-radius: var(--radius-card);
      background: var(--surface);
    }

    table.links tr.editor {
      margin-top: -8px;
    }

    table.links td {
      padding: 4px 0;
      border: none;
    }

    .cell-label {
      display: block;
      color: var(--muted);
      font-size: 12px;
    }

    td .actions {
      justify-content: stretch;
      margin-top: 8px;
    }

    td .actions button {
      flex: 1;
    }
  }
</style>
