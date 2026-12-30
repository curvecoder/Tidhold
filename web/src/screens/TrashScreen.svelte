<script lang="ts">
  import { untrack } from 'svelte'
  import { apiPath, type ApiClient } from '../lib/api'
  import type { RestoredEntry, TrashEntry, TrashListing } from '../lib/contracts'
  import { formatSize, parentOf } from '../lib/files'
  import { formatDateTime } from '../lib/forms'
  import { kindOf } from '../lib/kinds'
  import { t, tn } from '../lib/i18n.svelte'
  import { documentVisibility } from '../lib/presence'
  import { hrefOf } from '../lib/router'
  import { deletedWhat, expiryText, isCollection, placeText, trashRefreshMilliseconds } from '../lib/trash'
  import { trashDeletions, wholeTrash } from '../lib/deletions.svelte'
  import { Task } from '../lib/task.svelte'
  import DeletionStatus from '../components/DeletionStatus.svelte'
  import ErrorText from '../components/ErrorText.svelte'
  import Icon from '../components/Icon.svelte'
  import KindIcon from '../components/KindIcon.svelte'
  import { PendingQuestion } from '../lib/questions.svelte'
  import QuestionDialog from '../components/QuestionDialog.svelte'

  let { api }: { api: ApiClient } = $props()

  let listing = $state<TrashListing | null>(null)
  let restored = $state<RestoredEntry | null>(null)
  const loading = new Task()
  // Apart from the loading: reading the list again after a refused restore must not wipe its message.
  const acting = new Task()
  const deleting = $derived(trashDeletions.names)
  const emptying = $derived(trashDeletions.has(wholeTrash))

  let filter = $state('')
  /** The filter of the entries on screen, which follows the one typed. */
  let applied = $state('')

  // Two readings may cross after two deletions: the older one would bring back an entry that is gone.
  let readings = 0

  async function load() {
    const reading = ++readings
    const text = filter.trim()
    await loading.run(async () => {
      const read = await api.get<TrashListing>(text === '' ? '/api/trash' : `/api/trash?filter=${encodeURIComponent(text)}`)
      if (reading === readings) {
        listing = read
        applied = text
      }
    })
  }

  // Deletions made elsewhere, by Tidhold Sync above all, reach the trash while it is on screen. Without this, a trash just
  // emptied looks empty until the user leaves the page. Not with a filter: the server then reads the whole trash.
  let isRefreshing = false

  async function refresh() {
    if (isRefreshing || loading.busy || filter.trim() !== '' || !documentVisibility.isVisible()) {
      return
    }

    isRefreshing = true
    const reading = ++readings
    try {
      const read = await api.get<TrashListing>('/api/trash')
      if (reading === readings) {
        listing = read
        applied = ''
        loading.error = ''
      }
    } catch (error) {
      // The list only stays as it was. The next refresh reads it again.
      console.warn('The trash could not be read again.', error)
    } finally {
      isRefreshing = false
    }
  }

  $effect(() => {
    const timer = window.setInterval(() => void refresh(), trashRefreshMilliseconds)
    const forget = documentVisibility.onChange(() => void refresh())
    return () => {
      window.clearInterval(timer)
      forget()
    }
  })

  // Typing fast asks once more when the answer comes, not once per letter: the server reads the whole trash each time.
  let isFiltering = false

  async function applyFilter() {
    if (isFiltering) {
      return
    }

    isFiltering = true
    try {
      let asked: string
      do {
        asked = filter
        await load()
      } while (asked !== filter)
    } finally {
      isFiltering = false
    }
  }

  async function restore(entry: TrashEntry) {
    restored = null
    await acting.run(async () => {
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
      run: () => trashDeletions.run(entry.id, entry.name, () => api.delete(apiPath('trash', entry.id))),
    })
  }

  function empty() {
    questions.ask({
      title: t('trash.empty-confirm'),
      message: t('confirm.irreversible'),
      confirmLabel: t('trash.empty'),
      danger: true,
      run: () => {
        restored = null
        return trashDeletions.run(wholeTrash, '', () => api.delete('/api/trash'))
      },
    })
  }

  // Read at first, then after each deletion, also one started before the user went to another screen and came back.
  $effect(() => {
    trashDeletions.onEnd = load
    void untrack(load)
    return () => {
      trashDeletions.onEnd = null
      trashDeletions.forgetErrors()
    }
  })
</script>

<div class="toolbar">
  <h2>{t('trash.title')}</h2>
  <!-- With a filter, this button would still delete everything, also what is not shown. -->
  {#if listing !== null && listing.items.length > 0 && applied === '' && filter.trim() === ''}
    <button type="button" class="danger" disabled={deleting.length > 0} onclick={empty}>{emptying ? t('trash.emptying') : t('trash.empty')}</button>
  {/if}
</div>
<DeletionStatus deletions={trashDeletions} message={emptying ? t('trash.emptying') : deleting.length === 0 ? '' : t('entry.deleting-names', { names: deleting.join(', ') })} />
<ErrorText message={acting.error} />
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
  {#if listing.items.length > 0 || applied !== '' || filter !== ''}
    <label class="filter">
      {t('trash.filter')}
      <input type="search" bind:value={filter} oninput={applyFilter} autocomplete="off" />
    </label>
    <p class="muted" role="status">
      {#if applied !== '' && listing.items.length === 0}
        {t('trash.no-match')}
      {:else if listing.truncated}
        {tn(applied === '' ? 'trash.truncated' : 'trash.found-more', listing.items.length)}
      {:else if applied !== ''}
        {tn('trash.found', listing.items.length)}
      {/if}
    </p>
  {/if}
  {#if listing.items.length === 0}
    {#if applied === ''}<p class="muted">{t('trash.is-empty')}</p>{/if}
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
              {#if emptying || trashDeletions.has(entry.id)}
                <span class="deleting">{t('entry.deleting')}</span>
              {:else}
              <div class="actions">
                <button type="button" class="secondary" onclick={() => restore(entry)} aria-label={t('trash.restore-label', { name: entry.name })}>{t('trash.restore')}</button>
                <button type="button" class="danger" onclick={() => deleteForever(entry)} aria-label={t('trash.delete-label', { name: entry.name })}>{t('trash.delete')}</button>
              </div>
              {/if}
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

  .filter {
    max-width: 480px;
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

  .deleting {
    display: block;
    color: var(--muted);
    font-size: 14px;
    text-align: right;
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
