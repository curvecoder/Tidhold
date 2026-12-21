<script lang="ts">
  import { onMount } from 'svelte'
  import type { ApiClient } from '../lib/api'
  import type { ChannelResult, Diagnostics } from '../lib/contracts'
  import { formatSize } from '../lib/files'
  import { formatDateTime } from '../lib/forms'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'

  let { api }: { api: ApiClient } = $props()

  let diagnostics = $state<Diagnostics | null>(null)
  let results = $state<ChannelResult[] | null>(null)
  const loading = new Task()
  const testing = new Task()

  const forwardingText = {
    applied: 'the proxy is trusted and the client address is the real one',
    ignored: 'a proxy sends X-Forwarded-For but is not trusted: every client shares its address',
    direct: 'this request did not come through a proxy',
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
  <h3>Diagnostics</h3>
  <ErrorText message={loading.error} />
  {#if diagnostics}
    <dl class="facts">
      <dt>Version</dt><dd>{diagnostics.version}</dd>
      <dt>Started</dt><dd>{formatDateTime(diagnostics.startedAt)}</dd>
      <dt>Memory</dt><dd>{formatSize(diagnostics.memoryBytes)}</dd>
      <dt>Runtime</dt><dd>{diagnostics.runtime}, {diagnostics.operatingSystem}</dd>
      <dt>Data folder</dt><dd><code>{diagnostics.dataDirectory}</code></dd>
      <dt>Proxy</dt>
      <dd class:problem={diagnostics.proxy.forwarding === 'ignored'}>
        {forwardingText[diagnostics.proxy.forwarding]} ({diagnostics.proxy.clientAddress}, {diagnostics.proxy.scheme})
      </dd>
      <dt>Previews</dt>
      <dd>
        Thumbnail sandbox {diagnostics.previews.thumbnailSandbox ? 'on' : 'off'}, Office previews {diagnostics.previews.officePreviews ? 'on' : 'off'}
      </dd>
      <dt>Errors</dt><dd class:problem={diagnostics.recentErrors > 0}>{diagnostics.recentErrors} recently logged</dd>
      {#if diagnostics.lastUpdateFailure}
        <dt>Last update</dt>
        <dd class="problem">
          {diagnostics.lastUpdateFailure.failedVersion} failed on {formatDateTime(diagnostics.lastUpdateFailure.at)}, back to {diagnostics.lastUpdateFailure.runningVersion}
        </dd>
      {/if}
    </dl>

    <table aria-label="Checks">
      <thead><tr><th>Check</th><th>Status</th><th class="detail">Details</th></tr></thead>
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
      <a class="button" href="/api/admin/diagnostics/report" download>Download report</a>
      <button type="button" disabled={loading.busy} onclick={() => loading.run(load)}>Refresh</button>
    </div>
    <p class="muted">The report holds no password or token: you can attach it to a question.</p>
  {/if}
</section>

<section class="card">
  <h3>Notifications</h3>
  {#if diagnostics}
    {#if diagnostics.channels.length === 0}
      <p class="muted">No channel is set: alerts only go to the journal. Set <code>Tidhold:Notifications:Ntfy</code> or <code>Tidhold:Notifications:Email</code>.</p>
    {:else}
      <p>Alerts go to {diagnostics.channels.join(' and ')}.</p>
      <ErrorText message={testing.error} />
      <button type="button" disabled={testing.busy} onclick={sendTest}>Send a test notification</button>
      {#if results}
        <ul aria-label="Test results">
          {#each results as result (result.channel)}
            <li class:problem={result.error !== null}>{result.channel}: {result.error ?? 'sent'}</li>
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
