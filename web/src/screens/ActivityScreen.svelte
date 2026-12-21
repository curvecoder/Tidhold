<script lang="ts">
  import { onMount } from 'svelte'
  import type { ApiClient } from '../lib/api'
  import { activitySentence } from '../lib/activity'
  import type { ActivityFeed } from '../lib/contracts'
  import { formatDateTime } from '../lib/forms'
  import { t, tn } from '../lib/i18n.svelte'
  import { Task } from '../lib/task.svelte'
  import ErrorText from '../components/ErrorText.svelte'

  let { api, onRead }: { api: ApiClient; onRead: () => void } = $props()

  let feed = $state<ActivityFeed | null>(null)
  const loading = new Task()

  // The entries keep the state they were loaded with, so those that were new stay marked while the screen is open.
  async function load() {
    await loading.run(async () => {
      feed = await api.get<ActivityFeed>('/api/activity')
      if (feed.unread > 0) {
        await api.post('/api/activity/read')
        onRead()
      }
    })
  }

  onMount(() => {
    void load()
  })
</script>

<h2>{t('activity.title')}</h2>
<p class="muted">{t('activity.intro')}</p>
<ErrorText message={loading.error} />

{#if feed !== null}
  {#if feed.entries.length === 0}
    <p class="muted">{t('activity.empty')}</p>
  {:else}
    <ul class="card feed" aria-label={t('activity.title')}>
      {#each feed.entries as entry (entry.id)}
        <li class:unread={!entry.read}>
          <span class="sentence">
            {#if !entry.read}<span class="new">{t('activity.new')}</span>{/if}
            {activitySentence(entry, t, tn)}
          </span>
          <time class="muted" datetime={entry.createdAt}>{formatDateTime(entry.createdAt)}</time>
        </li>
      {/each}
    </ul>
  {/if}
{/if}

<style>
  .feed {
    list-style: none;
    margin: 0;
    padding: 0;
  }

  .feed li {
    display: flex;
    flex-wrap: wrap;
    align-items: baseline;
    justify-content: space-between;
    gap: 4px 16px;
    padding: 12px 16px;
    border-bottom: 1px solid var(--border);
  }

  .feed li:last-child {
    border-bottom: none;
  }

  .unread .sentence {
    font-weight: 600;
  }

  .new {
    margin-right: 8px;
    border-radius: 10px;
    padding: 0 6px;
    background: var(--accent);
    color: var(--accent-text);
    font-size: 12px;
    font-weight: 500;
    line-height: 18px;
  }

  time {
    font-size: 13px;
    white-space: nowrap;
  }
</style>
