<script lang="ts">
  import { formatSize } from '../lib/files'
  import type { UploadState, Uploads } from '../lib/uploads.svelte'

  let { uploads }: { uploads: Uploads } = $props()

  const summary = $derived(uploads.summary)
  const labels: Record<UploadState, string> = {
    waiting: 'Waiting',
    sending: 'Sending',
    sent: 'Sent',
    taken: 'Name taken',
    failed: 'Failed',
  }
</script>

{#if summary.total > 0}
  <section class="card" aria-label="Uploads">
    <div class="head">
      <h3>Uploads</h3>
      <p class="figure" aria-live="polite">
        {summary.sent} of {summary.total} files sent · {formatSize(summary.loaded)} of {formatSize(summary.bytes)}
        {#if summary.failed > 0}<span class="error"> · {summary.failed} failed</span>{/if}
        {#if summary.taken > 0}<span class="error"> · {summary.taken} with a taken name</span>{/if}
      </p>
    </div>
    <progress max={Math.max(summary.bytes, 1)} value={summary.loaded} aria-label="Progress of all uploads"></progress>
    {#if uploads.pausedFor !== null}
      <p class="muted">The server limits the number of requests: uploads resume in {uploads.pausedFor} s.</p>
    {/if}

    {#if uploads.visible.length > 0}
      <ul class="uploads">
        {#each uploads.visible as upload (upload.id)}
          <li data-state={upload.state}>
            <span class="name">{upload.path}</span>
            <span class="figure">{formatSize(upload.loaded)} / {formatSize(upload.file.size)} · {labels[upload.state]}</span>
            {#if upload.message}
              <span class="error">{upload.message}</span>
            {/if}
            {#if upload.state === 'taken'}
              <button type="button" class="secondary" onclick={() => uploads.replace(upload)} aria-label={`Replace ${upload.file.name}`}>Replace</button>
            {/if}
            {#if upload.state === 'sending'}
              <button type="button" class="secondary" onclick={() => uploads.cancel(upload)} aria-label={`Cancel ${upload.file.name}`}>Cancel</button>
            {/if}
          </li>
        {/each}
      </ul>
    {/if}

    <div class="actions">
      {#if summary.waiting > 0}
        <button type="button" class="secondary" onclick={() => uploads.cancelAll()}>Cancel all</button>
      {/if}
      {#if summary.failed > 0}
        <button type="button" onclick={() => uploads.retryFailed()}>Retry failed</button>
      {/if}
      {#if summary.taken > 1}
        <button type="button" onclick={() => uploads.replaceAll()}>Replace all</button>
      {/if}
      {#if summary.waiting === 0}
        <button type="button" class="secondary" onclick={() => uploads.clearFinished()}>Clear finished uploads</button>
      {/if}
    </div>
  </section>
{/if}

<style>
  section {
    margin-bottom: 24px;
  }

  .head {
    display: flex;
    flex-wrap: wrap;
    align-items: baseline;
    justify-content: space-between;
    gap: 4px 16px;
  }

  .head h3,
  .head p {
    margin: 0;
  }

  progress {
    display: block;
    width: 100%;
    height: 6px;
    margin: 12px 0;
    accent-color: var(--accent);
  }

  .uploads {
    list-style: none;
    margin: 0 0 16px;
    padding: 0;
    display: grid;
    gap: 12px;
  }

  .uploads li {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 4px 12px;
    padding-bottom: 12px;
    border-bottom: 1px solid var(--border);
  }

  .name {
    flex: 1 1 100%;
    min-width: 0;
    font-weight: 500;
    overflow-wrap: anywhere;
  }

  .actions {
    display: flex;
    flex-wrap: wrap;
    gap: 8px;
  }

  li[data-state='failed'] .figure,
  li[data-state='taken'] .figure {
    color: var(--danger);
  }
</style>
