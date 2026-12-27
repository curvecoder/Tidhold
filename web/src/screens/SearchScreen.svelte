<script lang="ts">
  import type { ApiClient } from '../lib/api'
  import type { SearchAnswer } from '../lib/contracts'
  import { formatSize } from '../lib/files'
  import { formatDateTime } from '../lib/forms'
  import { kindOf } from '../lib/kinds'
  import { t, tn } from '../lib/i18n.svelte'
  import { hrefOf } from '../lib/router'
  import { folderRouteOf, placeOf } from '../lib/search'
  import { Task } from '../lib/task.svelte'
  import ErrorText from '../components/ErrorText.svelte'
  import KindIcon from '../components/KindIcon.svelte'

  let { api, query }: { api: ApiClient; query: string } = $props()

  let answer = $state<SearchAnswer | null>(null)
  const loading = new Task()

  $effect(() => {
    const text = query
    // A search of a large home may end after the one that replaced it: only the last one asked is shown.
    let current = true
    answer = null
    void loading.run(async () => {
      try {
        const found = await api.get<SearchAnswer>(`/api/files/search?q=${encodeURIComponent(text)}`)
        if (current) {
          answer = found
        }
      } catch (error) {
        if (current) {
          throw error
        }
      }
    })
    return () => (current = false)
  })
</script>

<h2>{t('search.title', { query })}</h2>
<ErrorText message={loading.error} />

{#if answer === null}
  {#if !loading.error}
    <p class="muted" role="status">{t('search.running')}</p>
  {/if}
{:else}
  {#if answer.results.length === 0}
    <p class="muted">{t('search.none')}</p>
  {:else}
    <p class="muted" role="status">
      {tn('search.count', answer.results.length)}{#if answer.truncated}{' '}{t('search.truncated')}{/if}
    </p>
    <table aria-label={t('search.results')}>
      <thead>
        <tr><th scope="col">{t('search.column.name')}</th><th scope="col" class="detail">{t('search.column.in')}</th><th scope="col" class="detail">{t('search.column.size')}</th><th scope="col" class="detail">{t('search.column.modified')}</th></tr>
      </thead>
      <tbody>
        {#each answer.results as result (`${result.share ?? ''}/${result.path}`)}
          <tr>
            <td>
              <a class="name" href={hrefOf(folderRouteOf(result))}><KindIcon kind={kindOf(result.name, result.isFolder)} size={20} />{result.name}</a>
              <span class="details">{placeOf(result, t('search.your-files'))}</span>
            </td>
            <td class="detail">{placeOf(result, t('search.your-files'))}</td>
            <td class="detail figure">{result.size === null ? '' : formatSize(result.size)}</td>
            <td class="detail">{formatDateTime(result.modifiedAt)}</td>
          </tr>
        {/each}
      </tbody>
    </table>
  {/if}
{/if}

<style>
  .name {
    display: inline-flex;
    align-items: center;
    gap: 10px;
  }

  .details {
    display: none;
    margin-top: 4px;
    color: var(--muted);
    font-size: 12px;
  }

  @media (max-width: 40rem) {
    .detail {
      display: none;
    }

    .details {
      display: block;
    }
  }
</style>
