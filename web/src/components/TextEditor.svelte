<script lang="ts">
  import { onMount } from 'svelte'
  import { ApiError, type ApiClient } from '../lib/api'
  import { t } from '../lib/i18n.svelte'
  import { Task } from '../lib/task.svelte'
  import { decodeText, encodeText, isMarkdown, isStrongTag, type TextFormat } from '../lib/texts'
  import ErrorText from './ErrorText.svelte'
  import MarkdownView from './MarkdownView.svelte'
  import { PendingQuestion } from '../lib/questions.svelte'
  import QuestionDialog from './QuestionDialog.svelte'

  let {
    api,
    path,
    name,
    share,
    canWrite,
    onSaved,
    onClose,
  }: { api: ApiClient; path: string; name: string; share?: string; canWrite: boolean; onSaved: () => Promise<void>; onClose: () => void } = $props()

  let text = $state('')
  let original = $state('')
  let format: TextFormat = { byteOrderMark: false, lineBreak: '\n' }
  // The tag of the version the text came from: the save replaces the file only if it is still that version (ADR 0044).
  let etag: string | null = null
  let opened = $state(false)
  let notText = $state(false)
  let mode = $state<'write' | 'preview'>('write')
  let conflict = $state(false)
  let saved = $state(false)
  let untagged = $state(false)
  const task = new Task()
  const markdown = $derived(isMarkdown(name))
  const changed = $derived(text !== original)

  async function load() {
    const file = await api.readFile(path, share)
    const decoded = decodeText(file.bytes)
    etag = file.etag
    untagged = !isStrongTag(etag)
    if (decoded === null) {
      notText = true
      return
    }

    format = decoded
    text = original = decoded.text
    opened = true
  }

  async function save() {
    saved = false
    // Without a strong tag the server cannot tell whether the file changed since it was read: saving could overwrite
    // someone else's version, so the editor refuses until the file is read again with one.
    if (!isStrongTag(etag)) {
      untagged = true
      return
    }

    const tag = etag
    const succeeded = await task.run(async () => {
      try {
        etag = await api.save(path, new Blob([encodeText(text, format)]), tag, share)
        untagged = !isStrongTag(etag)
      } catch (error) {
        // Someone saved the file since it was opened: the user chooses between their text and the newer version.
        if (error instanceof ApiError && error.status === 412) {
          conflict = true
          return
        }

        throw error
      }

      original = text
      saved = true
      await onSaved()
    })
    if (!succeeded) {
      saved = false
    }
  }

  async function reload() {
    if (await task.run(load)) {
      conflict = false
      saved = false
    }
  }

  // The newer version stays among the file's versions: the next save replaces it with the user's text.
  async function keep() {
    if (await task.run(async () => void (etag = (await api.readFile(path, share)).etag))) {
      conflict = false
      untagged = !isStrongTag(etag)
    }
  }

  const questions = new PendingQuestion()

  function close() {
    if (!changed) {
      onClose()
      return
    }

    questions.ask({ title: t('editor.discard-confirm'), message: t('editor.discard-detail'), confirmLabel: t('editor.discard'), danger: true, run: onClose })
  }

  onMount(() => {
    void task.run(load)
  })
</script>

<section class="card editor" aria-label={t('editor.label')} data-testid="text-editor">
  <h3>{t('editor.title', { name })}</h3>
  <ErrorText message={task.error} />
  {#if notText}
    <p class="muted">{t('editor.not-text')}</p>
  {:else if !opened}
    <p class="muted">{t('editor.loading')}</p>
  {:else}
    {#if !canWrite}
      <p class="muted">{t('editor.read-only')}</p>
    {/if}
    {#if markdown}
      <div class="mode" role="group" aria-label={t('editor.mode')}>
        <button type="button" class="secondary" aria-pressed={mode === 'write'} onclick={() => (mode = 'write')}>{t('editor.write')}</button>
        <button type="button" class="secondary" aria-pressed={mode === 'preview'} onclick={() => (mode = 'preview')}>{t('editor.preview')}</button>
      </div>
    {/if}
    {#if markdown && mode === 'preview'}
      <MarkdownView source={text} />
    {:else}
      <textarea bind:value={text} readonly={!canWrite} spellcheck="false" aria-label={t('editor.text', { name })} oninput={() => (saved = false)}></textarea>
    {/if}
    {#if untagged && !conflict}
      <div class="conflict" role="alert">
        <p>{t('editor.no-tag')}</p>
        <div class="actions">
          <button type="button" class="secondary" onclick={reload} disabled={task.busy}>{t('editor.reload')}</button>
        </div>
      </div>
    {/if}
    {#if conflict}
      <div class="conflict" role="alert">
        <p>{t('editor.conflict')}</p>
        <div class="actions">
          <button type="button" class="secondary" onclick={reload} disabled={task.busy}>{t('editor.reload')}</button>
          <button type="button" class="secondary" onclick={keep} disabled={task.busy}>{t('editor.keep')}</button>
        </div>
      </div>
    {/if}
  {/if}
  <div class="actions">
    {#if opened && canWrite}
      <button type="button" onclick={save} disabled={task.busy || conflict || untagged || !changed}>{t('editor.save')}</button>
      <span class="muted" role="status">{saved ? t('editor.saved') : changed ? t('editor.unsaved') : ''}</span>
    {/if}
    <button type="button" class="secondary" onclick={close}>{t('editor.close')}</button>
  </div>
</section>

<QuestionDialog pending={questions} />

<style>
  .editor textarea {
    display: block;
    width: 100%;
    min-height: 50vh;
    resize: vertical;
    font-family: var(--mono);
    font-size: 0.9rem;
    line-height: 1.5;
    tab-size: 4;
  }

  .mode {
    display: flex;
    gap: 8px;
    margin-bottom: 12px;
  }

  .mode button[aria-pressed='true'] {
    background: var(--accent-soft);
    color: var(--accent);
  }

  .conflict {
    margin-top: 12px;
    padding: 12px;
    border-radius: var(--radius-control);
    background: var(--danger-soft);
  }

  .conflict p {
    margin: 0 0 8px;
  }

  .actions {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 8px;
    margin-top: 12px;
  }
</style>
