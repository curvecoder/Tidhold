<script lang="ts">
  import { onMount } from 'svelte'
  import type { ApiClient } from '../lib/api'
  import type { FileVersionListing } from '../lib/contracts'
  import { formatSize } from '../lib/files'
  import { formatDateTime } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { Task } from '../lib/task.svelte'
  import { versionContentUrl, versionUrl, versionsUrl } from '../lib/versions'
  import ErrorText from './ErrorText.svelte'
  import { PendingQuestion } from '../lib/questions.svelte'
  import QuestionDialog from './QuestionDialog.svelte'

  let {
    api,
    path,
    name,
    share,
    canWrite,
    onRestored,
    onClose,
  }: { api: ApiClient; path: string; name: string; share?: string; canWrite: boolean; onRestored: () => Promise<void>; onClose: () => void } = $props()

  let listing = $state<FileVersionListing | null>(null)
  const task = new Task()

  async function load() {
    listing = await api.get<FileVersionListing>(versionsUrl(path, share))
  }

  onMount(() => {
    void task.run(load)
  })

  const questions = new PendingQuestion()

  function restore(id: string, date: string) {
    questions.ask({
      title: t('versions.restore-confirm', { name, date }),
      message: t('versions.restore-detail'),
      confirmLabel: t('versions.restore'),
      danger: false,
      run: () =>
        task.run(async () => {
          await api.post(versionUrl(id, path, share, 'restore'))
          await load()
          await onRestored()
        }),
    })
  }

  function remove(id: string, date: string) {
    questions.ask({
      title: t('versions.delete-confirm', { name, date }),
      message: t('versions.delete-detail'),
      confirmLabel: t('versions.delete'),
      danger: true,
      run: () =>
        task.run(async () => {
          await api.delete(versionUrl(id, path, share))
          await load()
        }),
    })
  }
</script>

<section class="card" aria-label={t('versions.label')}>
  <h3>{t('versions.title', { name })}</h3>
  <ErrorText message={task.error} />
  {#if listing !== null}
    {#if listing.versions.length === 0}
      <p class="muted">{listing.enabled ? t('versions.none') : t('versions.off')}</p>
    {:else}
      <p class="muted">{t('versions.kept-for', { days: listing.retentionDays })}</p>
      <ul class="versions" data-testid="versions">
        {#each listing.versions as version (version.id)}
          <li>
            <span class="figure">{t('versions.summary', { date: formatDateTime(version.replacedAt), size: formatSize(version.size), user: version.replacedBy })}</span>
            <span class="actions">
              <a class="button secondary" href={versionContentUrl(version.id, path, share)} download aria-label={t('versions.download-label', { date: formatDateTime(version.replacedAt) })}>{t('versions.download')}</a>
              {#if canWrite}
                <button type="button" onclick={() => restore(version.id, formatDateTime(version.replacedAt))} disabled={task.busy} aria-label={t('versions.restore-label', { date: formatDateTime(version.replacedAt) })}>{t('versions.restore')}</button>
                <button type="button" class="danger" onclick={() => remove(version.id, formatDateTime(version.replacedAt))} disabled={task.busy} aria-label={t('versions.delete-label', { date: formatDateTime(version.replacedAt) })}>{t('versions.delete')}</button>
              {/if}
            </span>
          </li>
        {/each}
      </ul>
    {/if}
  {/if}
  <div class="actions">
    <button type="button" class="secondary" onclick={onClose}>{t('versions.close')}</button>
  </div>
</section>

<QuestionDialog pending={questions} />

<style>
  .versions {
    list-style: none;
    margin: 0 0 16px;
    padding: 0;
    display: grid;
    gap: 8px;
  }

  .versions li {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    justify-content: space-between;
    gap: 8px;
  }

  .versions .actions {
    display: flex;
    flex-wrap: wrap;
    gap: 8px;
  }
</style>
