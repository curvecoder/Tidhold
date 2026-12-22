<script lang="ts">
  import { onMount } from 'svelte'
  import { apiPath, type ApiClient } from '../lib/api'
  import type { LinkCreated, LinkLimits, LinkSummary } from '../lib/contracts'
  import { formatDateTime, onSubmit } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { expiryAfterDays, linkUseText, publicLinkUrl } from '../lib/links'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'
  import { PendingQuestion } from '../lib/questions.svelte'
  import QuestionDialog from './QuestionDialog.svelte'

  let { api, path, name, isFolder, onClose }: { api: ApiClient; path: string; name: string; isFolder: boolean; onClose: () => void } = $props()

  let limits = $state<LinkLimits | null>(null)
  let days = $state(1)
  let password = $state('')
  let downloadLimit = $state<number | null>(null)
  let drop = $state(false)
  let dropMegabytes = $state<number | null>(null)
  let created = $state<{ url: string; expiresAt: string } | null>(null)
  let copied = $state(false)
  let existing = $state<LinkSummary[]>([])
  const task = new Task()

  // The owner's links are few (a setting caps them), so the panel keeps those to this entry from the full list.
  async function loadExisting() {
    existing = (await api.get<LinkSummary[]>('/api/links')).filter((link) => link.path === path)
  }

  onMount(() => {
    void task.run(async () => {
      limits = await api.get<LinkLimits>('/api/links/limits')
      days = limits.defaultDays
      await loadExisting()
    })
  })

  const questions = new PendingQuestion()

  function revoke(link: LinkSummary) {
    questions.ask({
      title: t('link-panel.revoke-confirm', { name }),
      message: t('link-panel.revoke-detail'),
      confirmLabel: t('link-panel.revoke'),
      danger: true,
      run: () =>
        task.run(async () => {
          await api.delete(apiPath('links', link.id))
          await loadExisting()
        }),
    })
  }

  async function create() {
    await task.run(async () => {
      const result = await api.post<LinkCreated>('/api/links', {
        path,
        expiresAt: expiryAfterDays(new Date(), days),
        password: password.length === 0 ? null : password,
        downloadLimit: drop || downloadLimit === null || downloadLimit === 0 ? null : downloadLimit,
        drop,
        dropLimitMegabytes: drop && dropMegabytes !== null && dropMegabytes > 0 ? dropMegabytes : null,
      })
      created = { url: publicLinkUrl(window.location.origin, result.token), expiresAt: result.expiresAt }
      password = ''
      await loadExisting()
    })
  }

  async function copy() {
    if (created !== null) {
      await navigator.clipboard.writeText(created.url)
      copied = true
    }
  }
</script>

<section class="card" aria-label={t('link-panel.label')}>
  <h3>{t('link-panel.title', { name })}</h3>
  <ErrorText message={task.error} />
  {#if created !== null}
    <p>{t('link-panel.copy-now', { date: formatDateTime(created.expiresAt) })}</p>
    <div class="inline">
      <label>
        {t('link-panel.link')}
        <input readonly value={created.url} onfocus={(event) => event.currentTarget.select()} />
      </label>
      <button type="button" onclick={copy}>{copied ? t('link-panel.copied') : t('link-panel.copy')}</button>
    </div>
  {:else if limits !== null}
    <p class="muted">
      {isFolder ? t(drop ? 'link-panel.anyone-drop' : 'link-panel.anyone-folder') : t('link-panel.anyone-file')}
    </p>
    <form onsubmit={onSubmit(create)}>
      {#if isFolder}
        <fieldset class="kind">
          <legend>{t('link-panel.kind')}</legend>
          <label class="choice"><input type="radio" name="link-kind" value={false} bind:group={drop} /> {t('link-panel.kind-read')}</label>
          <label class="choice"><input type="radio" name="link-kind" value={true} bind:group={drop} /> {t('link-panel.kind-drop')}</label>
        </fieldset>
      {/if}
      <label>
        {t('link-panel.expires-in')}
        <input type="number" bind:value={days} min="1" max={limits.maximumDays} required />
      </label>
      <label>
        {t('link-panel.password')}
        <input type="password" bind:value={password} minlength={limits.passwordMinimumLength} maxlength={limits.passwordMaximumLength} autocomplete="new-password" />
      </label>
      {#if drop}
        <label>
          {t('link-panel.drop-limit')}
          <input type="number" bind:value={dropMegabytes} min="1" max={limits.maximumDropMegabytes} placeholder={`${limits.maximumDropMegabytes}`} />
        </label>
      {:else}
        <label>
          {t('link-panel.download-limit')}
          <input type="number" bind:value={downloadLimit} min="1" max={limits.maximumDownloadLimit} />
        </label>
      {/if}
      <button type="submit" disabled={task.busy}>{t('link-panel.create')}</button>
    </form>
  {/if}
  <h4>{t('link-panel.links-to', { name })}</h4>
  {#if existing.length === 0}
    <p class="muted">{isFolder ? t('link-panel.none-folder') : t('link-panel.none-file')}</p>
  {:else}
    <ul class="links">
      {#each existing as link (link.id)}
        <li>
          <span>
            {#if link.isDrop}
              {t(link.hasPassword ? 'link-panel.summary-drop-password' : 'link-panel.summary-drop', { date: formatDateTime(link.expiresAt), use: linkUseText(link) })}
            {:else}
              {t(link.hasPassword ? 'link-panel.summary-password' : 'link-panel.summary', { date: formatDateTime(link.expiresAt), downloads: linkUseText(link) })}
            {/if}
            {#if link.suspended}
              <strong class="suspended">{t('link-panel.suspended')}</strong>
            {/if}
          </span>
          <button type="button" class="danger" onclick={() => revoke(link)} aria-label={t('link-panel.revoke-label', { date: formatDateTime(link.expiresAt) })}>{t('link-panel.revoke')}</button>
        </li>
      {/each}
    </ul>
  {/if}
  <div class="actions">
    <button type="button" class="secondary" onclick={onClose}>{t('link-panel.close')}</button>
  </div>
</section>

<QuestionDialog pending={questions} />

<style>
  .suspended {
    display: block;
    color: var(--danger);
  }

  .kind {
    border: 0;
    margin: 0 0 12px;
    padding: 0;
    display: grid;
    gap: 4px;
  }

  .kind legend {
    padding: 0;
    margin-bottom: 4px;
  }

  .choice {
    display: flex;
    align-items: center;
    gap: 8px;
  }

  .links {
    list-style: none;
    margin: 0 0 16px;
    padding: 0;
    display: grid;
    gap: 8px;
  }

  .links li {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    justify-content: space-between;
    gap: 8px;
  }
</style>
