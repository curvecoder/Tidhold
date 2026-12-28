<script lang="ts">
  import { formatSize } from '../lib/files'
  import { t, tn } from '../lib/i18n.svelte'
  import type { UploadState, Uploads } from '../lib/uploads.svelte'

  let { uploads }: { uploads: Uploads } = $props()

  const summary = $derived(uploads.summary)
  const labels: Record<UploadState, string> = {
    waiting: 'upload-panel.state.waiting',
    sending: 'upload-panel.state.sending',
    sent: 'upload-panel.state.sent',
    taken: 'upload-panel.state.taken',
    failed: 'upload-panel.state.failed',
  }
</script>

{#if summary.total > 0}
  <section class="card" aria-label={t('upload-panel.label')}>
    <div class="head">
      <h3>{t('upload-panel.title')}</h3>
      <!-- Silent while files go: read aloud at each change, the figures would never stop. -->
      <p class="figure" aria-live={uploads.running ? 'off' : 'polite'}>
        {tn('upload-panel.summary', summary.total, { sent: summary.sent, total: summary.total, loaded: formatSize(summary.loaded), bytes: formatSize(summary.bytes) })}
        {#if summary.failed > 0}<span class="error"> {tn('upload-panel.failed', summary.failed)}</span>{/if}
        {#if summary.taken > 0}<span class="error"> {tn('upload-panel.taken', summary.taken)}</span>{/if}
      </p>
    </div>
    <progress max={Math.max(summary.bytes, 1)} value={summary.loaded} aria-label={t('upload-panel.progress')}></progress>
    {#if uploads.pausedFor !== null}
      <p class="muted">{t('upload-panel.paused', { seconds: uploads.pausedFor })}</p>
    {/if}

    {#if uploads.visible.length > 0}
      <ul class="uploads">
        {#each uploads.visible as upload (upload.id)}
          <li data-state={upload.state}>
            <span class="name">{upload.path}</span>
            <span class="figure">{t('upload-panel.item', { loaded: formatSize(upload.loaded), total: formatSize(upload.file.size), state: t(labels[upload.state]) })}</span>
            {#if upload.message}
              <span class="error">{upload.message}</span>
            {/if}
            {#if upload.state === 'taken'}
              <button type="button" class="secondary" onclick={() => uploads.replace(upload)} aria-label={t('upload-panel.replace-label', { name: upload.file.name })}>{t('upload-panel.replace')}</button>
            {/if}
            {#if upload.state === 'sending'}
              <button type="button" class="secondary" onclick={() => uploads.cancel(upload)} aria-label={t('upload-panel.cancel-label', { name: upload.file.name })}>{t('upload-panel.cancel')}</button>
            {/if}
          </li>
        {/each}
      </ul>
    {/if}

    <div class="actions">
      {#if summary.waiting > 0}
        <button type="button" class="secondary" onclick={() => uploads.cancelAll()}>{t('upload-panel.cancel-all')}</button>
      {/if}
      {#if summary.failed > 0}
        <button type="button" onclick={() => uploads.retryFailed()}>{t('upload-panel.retry-failed')}</button>
      {/if}
      {#if summary.taken > 1}
        <button type="button" onclick={() => uploads.replaceAll()}>{t('upload-panel.replace-all')}</button>
      {/if}
      {#if summary.waiting === 0}
        <button type="button" class="secondary" onclick={() => uploads.clearFinished()}>{t('upload-panel.clear-finished')}</button>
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
