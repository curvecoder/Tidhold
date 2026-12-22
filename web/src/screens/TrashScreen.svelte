<script lang="ts">
  import { onMount } from 'svelte'
  import { apiPath, type ApiClient } from '../lib/api'
  import type { RestoredEntry, TrashEntry, TrashListing } from '../lib/contracts'
  import { formatSize, parentOf } from '../lib/files'
  import { formatDateTime } from '../lib/forms'
  import { kindOf } from '../lib/kinds'
  import { t, tn } from '../lib/i18n.svelte'
  import { hrefOf } from '../lib/router'
  import { deletedWhat, expiryText, isCollection, placeText } from '../lib/trash'
  import { Task } from '../lib/task.svelte'
  import ErrorText from '../components/ErrorText.svelte'
  import Icon from '../components/Icon.svelte'
  import KindIcon from '../components/KindIcon.svelte'
  import { PendingQuestion } from '../lib/questions.svelte'
  import QuestionDialog from '../components/QuestionDialog.svelte'

  let { api }: { api: ApiClient } = $props()

  let listing = $state<TrashListing | null>(null)
  let restored = $state<RestoredEntry | null>(null)
  const loading = new Task()

  async function load() {
    await loading.run(async () => {
      listing = await api.get<TrashListing>('/api/trash')
    })
  }

  async function restore(entry: TrashEntry) {
    restored = null
    await loading.run(async () => {
      restored = await api.post<RestoredEntry>(`${apiPath('trash', entry.id)}/restore`)
    })
    await load()
  }

  const questions = new PendingQuestion()

  function deleteForever(entry: TrashEntry) {
    questions.ask({
      title: t('trash.delete-confirm', { what: deletedWhat(entry) }),
      message: t('confirm.irreversible'),
      confirmLabel: t('trash.delete'),
      danger: true,
      run: async () => {
        await loading.run(() => api.delete(apiPath('trash', entry.id)))
        await load()
      },
    })
  }

  function empty() {
    questions.ask({
      title: t('trash.empty-confirm'),
      message: t('confirm.irreversible'),
      confirmLabel: t('trash.empty'),
      danger: true,
      run: async () => {
        restored = null
        await loading.run(() => api.delete('/api/trash'))
        await load()
      },
    })
  }

  onMount(() => {
    void load()
  })
</script>

<div class="toolbar">
  <h2>{t('trash.title')}</h2>
  {#if listing !== null && listing.items.length > 0}
    <button type="button" class="danger" onclick={empty}>{t('trash.empty')}</button>
  {/if}
</div>
<ErrorText message={loading.error} />

{#if restored !== null}
  <p class="notice" role="status">
    {#if restored.path === null}
      {t('trash.collection-restored', { name: restored.name })} <a href={hrefOf({ name: 'calendars' })}>{t('trash.calendars')}</a>
    {:else}
      {t('trash.restored-to')} <a href={hrefOf({ name: 'files', path: parentOf(restored.path) })}>{restored.path}</a>
    {/if}
  </p>
{/if}

{#if listing !== null}
  <p class="muted">
    {tn('trash.intro', listing.retentionDays)}
  </p>
  {#if listing.items.length === 0}
    <p class="muted">{t('trash.is-empty')}</p>
  {:else}
    <table aria-label={t('trash.title')}>
      <thead>
        <tr><th scope="col">{t('trash.column.name')}</th><th scope="col" class="detail">{t('trash.column.was-in')}</th><th scope="col" class="detail">{t('trash.column.size')}</th><th scope="col">{t('trash.column.deleted')}</th><th scope="col"></th></tr>
      </thead>
      <tbody>
        {#each listing.items as entry (entry.id)}
          <tr>
            <td>
              <span class="name">
                {#if isCollection(entry)}
                  <span class="tile kind" aria-hidden="true"><Icon name={entry.kind === 'calendar' ? 'calendar' : 'contact'} size={20} /></span>
                {:else}
                  <KindIcon kind={kindOf(entry.name, entry.isFolder)} size={20} />
                {/if}
                {entry.name}
              </span>
              <span class="details">{placeText(entry)} · <span class="figure">{formatSize(entry.size)}</span></span>
            </td>
            <td class="detail">{placeText(entry)}</td>
            <td class="detail figure">{formatSize(entry.size)}</td>
            <td>
              {t('trash.deleted-by', { date: formatDateTime(entry.deletedAt), name: entry.deletedBy })}
              <span class="expiry">{expiryText(entry.expiresAt, new Date())}</span>
            </td>
            <td>
              <div class="actions">
                <button type="button" class="secondary" onclick={() => restore(entry)} aria-label={t('trash.restore-label', { name: entry.name })}>{t('trash.restore')}</button>
                <button type="button" class="danger" onclick={() => deleteForever(entry)} aria-label={t('trash.delete-label', { name: entry.name })}>{t('trash.delete')}</button>
              </div>
            </td>
          </tr>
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

  .name {
    display: inline-flex;
    align-items: center;
    gap: 10px;
  }

  .expiry {
    display: block;
    color: var(--muted);
    font-size: 13px;
  }

  .details {
    display: none;
    margin-top: 4px;
    color: var(--muted);
    font-size: 12px;
  }

  td .actions {
    justify-content: flex-end;
  }

  @media (max-width: 40rem) {
    .detail {
      display: none;
    }

    .details {
      display: block;
    }

    td .actions {
      flex-direction: column;
      align-items: stretch;
    }
  }

  .notice {
    padding: 8px 12px;
    border-radius: var(--radius-control);
    background: var(--accent-soft);
  }
</style>
