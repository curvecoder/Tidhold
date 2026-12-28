<script lang="ts">
  import { onMount } from 'svelte'
  import type { ApiClient } from '../lib/api'
  import type { ChannelResult, Diagnostics } from '../lib/contracts'
  import { formatSize } from '../lib/files'
  import { formatDateTime } from '../lib/forms'
  import { t, tn } from '../lib/i18n.svelte'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'

  let { api }: { api: ApiClient } = $props()

  let diagnostics = $state<Diagnostics | null>(null)
  let results = $state<ChannelResult[] | null>(null)
  const loading = new Task()
  const testing = new Task()

  const forwardingText = {
    applied: 'diagnostics.forwarding.applied',
    ignored: 'diagnostics.forwarding.ignored',
    direct: 'diagnostics.forwarding.direct',
  }

  async function load() {
    diagnostics = await api.get<Diagnostics>('/api/admin/diagnostics')
  }

  async function sendTest() {
    results = null
    await testing.run(async () => {
      results = await api.post<ChannelResult[]>('/api/admin/notifications/test')
    })
  }

  onMount(() => {
    void loading.run(load)
  })
</script>

<section class="card">
  <h3>{t('diagnostics.title')}</h3>
  <ErrorText message={loading.error} />
  {#if diagnostics}
    <dl class="facts">
      <dt>{t('diagnostics.version')}</dt><dd>{diagnostics.version}</dd>
      <dt>{t('diagnostics.started')}</dt><dd>{formatDateTime(diagnostics.startedAt)}</dd>
      <dt>{t('diagnostics.memory')}</dt><dd>{formatSize(diagnostics.memoryBytes)}</dd>
      <dt>{t('diagnostics.runtime')}</dt><dd>{diagnostics.runtime}, {diagnostics.operatingSystem}</dd>
      <dt>{t('diagnostics.data-folder')}</dt><dd><code>{diagnostics.dataDirectory}</code></dd>
      <dt>{t('diagnostics.proxy')}</dt>
      <dd class:problem={diagnostics.proxy.forwarding === 'ignored'}>
        {t(forwardingText[diagnostics.proxy.forwarding])} ({diagnostics.proxy.clientAddress}, {diagnostics.proxy.scheme})
      </dd>
      <dt>{t('diagnostics.previews-title')}</dt>
      <dd>
        {t('diagnostics.previews', {
          thumbnails: diagnostics.previews.thumbnailSandbox ? t('diagnostics.on') : t('diagnostics.off'),
          office: diagnostics.previews.officePreviews ? t('diagnostics.on') : t('diagnostics.off'),
        })}
      </dd>
      {#if diagnostics.previews.lastFailure}
        <dt>{t('diagnostics.last-preview-failure')}</dt>
        <dd class="problem">
          {t(diagnostics.previews.lastFailure.kind === 'document' ? 'diagnostics.document-preview-failed' : 'diagnostics.thumbnail-failed', {
            date: formatDateTime(diagnostics.previews.lastFailure.at),
          })}
          <code class="reason">{diagnostics.previews.lastFailure.reason}</code>
        </dd>
      {/if}
      <dt>{t('diagnostics.errors')}</dt><dd class:problem={diagnostics.recentErrors > 0}>{tn('diagnostics.recent-errors', diagnostics.recentErrors)}</dd>
      {#if diagnostics.lastUpdateFailure}
        <dt>{t('diagnostics.last-update')}</dt>
        <dd class="problem">
          {t('diagnostics.update-failed', {
            failed: diagnostics.lastUpdateFailure.failedVersion,
            date: formatDateTime(diagnostics.lastUpdateFailure.at),
            running: diagnostics.lastUpdateFailure.runningVersion,
          })}
        </dd>
      {/if}
      <dt>{t('diagnostics.last-backup')}</dt>
      {#if !diagnostics.lastBackup}
        <dd class="muted">{t('diagnostics.backup-never')}</dd>
      {:else if diagnostics.lastBackup.result === 'succeeded'}
        <dd>
          {t('diagnostics.backup-succeeded', {
            date: formatDateTime(diagnostics.lastBackup.finishedAt),
            size: formatSize(diagnostics.lastBackup.sizeBytes),
            destination: diagnostics.lastBackup.destination ?? '',
          })}
        </dd>
      {:else}
        <dd class:problem={!(Date.parse(diagnostics.lastBackup.scheduleOffAt ?? '') >= Date.parse(diagnostics.lastBackup.finishedAt))}>
          {t(diagnostics.lastBackup.result === 'failed' ? 'diagnostics.backup-failed' : 'diagnostics.backup-check-failed', {
            date: formatDateTime(diagnostics.lastBackup.finishedAt),
            destination: diagnostics.lastBackup.destination ?? '',
            problem: diagnostics.lastBackup.problem ?? '',
          })}
        </dd>
      {/if}
      {#if diagnostics.lastBackup?.scheduleOffAt}
        <dt>{t('diagnostics.backup-schedule')}</dt>
        <dd class="muted">{t('diagnostics.backup-schedule-off')}</dd>
      {/if}
    </dl>

    <table aria-label={t('diagnostics.checks')}>
      <thead><tr><th>{t('diagnostics.column.check')}</th><th>{t('diagnostics.column.status')}</th><th class="detail">{t('diagnostics.column.details')}</th></tr></thead>
      <tbody>
        {#each diagnostics.checks as check (check.name)}
          <tr>
            <td>{check.name}</td>
            <td><span class="status" class:problem={check.status !== 'Healthy'}>{check.status}</span></td>
            <td class="detail muted">{check.description ?? ''}</td>
          </tr>
        {/each}
      </tbody>
    </table>

    <div class="buttons">
      <a class="button" href="/api/admin/diagnostics/report" download>{t('diagnostics.download-report')}</a>
      <button type="button" disabled={loading.busy} onclick={() => loading.run(load)}>{t('diagnostics.refresh')}</button>
    </div>
    <p class="muted">{t('diagnostics.report-note')}</p>
  {/if}
</section>

<section class="card">
  <h3>{t('diagnostics.notifications')}</h3>
  {#if diagnostics}
    {#if diagnostics.channels.length === 0}
      <p class="muted">{t('diagnostics.no-channel-before')} <code>Tidhold:Notifications:Ntfy</code> {t('diagnostics.no-channel-or')} <code>Tidhold:Notifications:Email</code>.</p>
    {:else}
      <p>{t('diagnostics.alerts-go-to', { channels: diagnostics.channels.join(t('diagnostics.channels-separator')) })}</p>
      <ErrorText message={testing.error} />
      <button type="button" disabled={testing.busy} onclick={sendTest}>{t('diagnostics.send-test')}</button>
      {#if results}
        <ul aria-label={t('diagnostics.test-results')}>
          {#each results as result (result.channel)}
            <li class:problem={result.error !== null}>{result.channel}: {result.error ?? t('diagnostics.sent')}</li>
          {/each}
        </ul>
      {/if}
    {/if}
  {/if}
</section>

<style>
  .facts {
    display: grid;
    grid-template-columns: max-content 1fr;
    gap: 4px 16px;
    margin: 0 0 16px;
  }

  .facts dt {
    color: var(--muted);
  }

  .facts dd {
    margin: 0;
    overflow-wrap: anywhere;
  }

  .reason {
    display: block;
    margin-top: 4px;
    white-space: pre-wrap;
    overflow-wrap: anywhere;
  }

  .problem {
    color: var(--danger);
  }

  .buttons {
    display: flex;
    flex-wrap: wrap;
    gap: 8px;
    margin-top: 16px;
  }

  @media (max-width: 40rem) {
    .detail {
      display: none;
    }

    .facts {
      grid-template-columns: 1fr;
    }
  }
</style>
