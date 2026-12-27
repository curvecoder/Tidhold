<script lang="ts">
  import { onMount, tick } from 'svelte'
  import type { ApiClient } from '../lib/api'
  import type { FileEntry, FolderListing } from '../lib/contracts'
  import { breadcrumbs, joinPath, listUrl, parentOf, spaceQuery } from '../lib/files'
  import { canMoveInto, canOpenWhileMoving, type MovedItem } from '../lib/folderpicker'
  import { onSubmit } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { kindOf } from '../lib/kinds'
  import { Task } from '../lib/task.svelte'
  import KindIcon from './KindIcon.svelte'
  import FolderPlus from '@lucide/svelte/icons/folder-plus'

  let {
    api,
    item,
    title,
    confirmLabel,
    rootName,
    share,
    onPick,
    onPickFile,
    onCancel,
  }: {
    api: ApiClient
    /** The item being moved, when the picker chooses where it goes. */
    item?: MovedItem
    title: string
    confirmLabel: string
    /** The name of the top of the space: the home, or the shared folder. */
    rootName: string
    share?: string
    onPick: (target: string) => unknown
    /** When given, files are listed too, and clicking one picks it. */
    onPickFile?: (folder: string, file: string) => unknown
    onCancel: () => void
  } = $props()

  const id = $props.id()
  let dialog: HTMLDialogElement | undefined = $state()
  let heading: HTMLHeadingElement | undefined = $state()
  let opened = $state<string | null>(null)
  // The picker opens where the item is: a move is most often to a neighbouring folder.
  const current = $derived(opened ?? (item ? parentOf(item.path) : ''))
  let entries = $state<FileEntry[]>([])
  let naming = $state(false)
  let field = $state<HTMLInputElement>()
  let folderName = $state('')
  const task = new Task()
  // Outside a move, the top of the space is not a choice: it is what choosing nothing means.
  const allowed = $derived(item ? canMoveInto(current, item) : current !== '')

  // Two folders clicked quickly: only the last one opens, whichever answer comes first.
  let readings = 0

  async function open(folder: string) {
    const reading = ++readings
    const listing = await api.get<FolderListing>(listUrl(folder, share))
    if (reading !== readings) {
      return
    }

    opened = folder
    entries = listing.entries.filter((entry: FileEntry) => entry.isFolder || onPickFile !== undefined)
  }

  function go(folder: string) {
    void task.run(() => open(folder))
  }

  async function startFolder() {
    naming = true
    await tick()
    field?.focus()
  }

  // Escape in the name field gives up the new folder only, where the dialog would otherwise close as a whole.
  function stopNaming(event: KeyboardEvent) {
    if (event.key === 'Escape') {
      event.preventDefault()
      naming = false
    }
  }

  async function createFolder() {
    const created = joinPath(current, folderName.trim())
    if (await task.run(() => api.post(`/api/files/folders${spaceQuery(share, '?')}`, { path: created }).then(() => open(current)))) {
      naming = false
      folderName = ''
    }
  }

  onMount(() => {
    const opener = document.activeElement instanceof HTMLElement ? document.activeElement : null
    dialog?.showModal()
    heading?.focus()
    go(current)
    return () => opener?.focus()
  })
</script>

<!-- Escape closes the native dialog itself, and its close event is the cancellation. -->
<dialog bind:this={dialog} class="picker" aria-labelledby="{id}-title" onclose={onCancel}>
  <h2 id="{id}-title" tabindex="-1" bind:this={heading}>{title}</h2>
  <nav aria-label={t('picker.path')}>
    <ol class="crumbs">
      <li><button type="button" class="crumb" aria-current={current === '' ? 'location' : undefined} onclick={() => go('')}>{rootName}</button></li>
      {#each breadcrumbs(current) as crumb (crumb.path)}
        <li><button type="button" class="crumb" aria-current={crumb.path === current ? 'location' : undefined} onclick={() => go(crumb.path)}>{crumb.name}</button></li>
      {/each}
    </ol>
  </nav>

  <ul class="folders" aria-label={onPickFile ? t('picker.entries') : t('picker.folders')} aria-busy={task.busy}>
    {#each entries as entry (entry.name)}
      {@const target = joinPath(current, entry.name)}
      <li>
        {#if entry.isFolder}
          <button type="button" class="folder" disabled={item && !canOpenWhileMoving(target, item)} onclick={() => go(target)} aria-label={t('picker.open', { name: entry.name })}>
            <KindIcon kind="folder" size={18} />
            <span>{entry.name}</span>
          </button>
        {:else}
          <button type="button" class="folder" onclick={() => onPickFile?.(current, entry.name)} aria-label={t('picker.choose-file', { name: entry.name })}>
            <KindIcon kind={kindOf(entry.name, false)} size={18} />
            <span>{entry.name}</span>
          </button>
        {/if}
      </li>
    {:else}
      <li class="muted">{task.busy ? t('lazy.loading') : onPickFile ? t('picker.nothing') : t('picker.empty')}</li>
    {/each}
  </ul>

  {#if naming}
    <form class="new" onsubmit={onSubmit(createFolder)}>
      <label>
        {t('files.folder-name')}
        <input bind:this={field} bind:value={folderName} required onkeydown={stopNaming} />
      </label>
      <button type="submit" disabled={task.busy}>{t('files.create-folder')}</button>
      <button type="button" class="secondary" onclick={() => (naming = false)}>{t('entry.cancel')}</button>
    </form>
  {/if}

  {#if task.error}
    <p class="error" role="alert">{task.error}</p>
  {/if}

  <div class="actions">
    {#if !naming}
      <button type="button" class="secondary new-folder" onclick={startFolder}>
        <FolderPlus size={16} aria-hidden="true" />
        {t('files.new-folder')}
      </button>
    {/if}
    <span class="spacer"></span>
    <button type="button" class="secondary" onclick={onCancel}>{t('entry.cancel')}</button>
    <button type="button" disabled={!allowed || task.busy} onclick={() => onPick(current)}>{confirmLabel}</button>
  </div>
</dialog>

<style>
  .picker {
    box-sizing: border-box;
    width: min(520px, calc(100vw - 32px));
    padding: 24px;
    border: 1px solid var(--border);
    border-radius: var(--radius-card);
    background: var(--surface);
    color: var(--text);
  }

  .picker::backdrop {
    background: rgb(12 12 13 / 48%);
  }

  h2 {
    margin-bottom: 12px;
    font-size: 16px;
    overflow-wrap: anywhere;
  }

  h2:focus {
    outline: none;
  }

  .crumbs {
    display: flex;
    flex-wrap: wrap;
    gap: 4px;
    margin: 0 0 12px;
    padding: 0;
    list-style: none;
  }

  .crumbs li + li::before {
    content: '/';
    margin-right: 4px;
    color: var(--secondary);
  }

  .crumb {
    padding: 2px 4px;
    border: none;
    background: none;
    color: var(--accent);
  }

  .crumb[aria-current] {
    color: var(--text);
    font-weight: 600;
  }

  .folders {
    max-height: 320px;
    margin: 0 0 12px;
    padding: 4px 0;
    overflow-y: auto;
    border: 1px solid var(--border);
    border-radius: var(--radius-control);
    list-style: none;
  }

  .folders li.muted {
    padding: 8px 12px;
  }

  .folder {
    display: flex;
    align-items: center;
    justify-content: flex-start;
    gap: 8px;
    width: 100%;
    padding: 8px 12px;
    border: none;
    border-radius: 0;
    background: none;
    color: var(--text);
    text-align: left;
  }

  .folder:hover:not(:disabled) {
    background: var(--accent-soft);
  }

  .folder:disabled {
    color: var(--secondary);
  }

  .new {
    display: flex;
    flex-wrap: wrap;
    align-items: flex-end;
    gap: 8px;
    margin-bottom: 12px;
  }

  .actions {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 8px;
  }

  .new-folder {
    display: inline-flex;
    align-items: center;
    gap: 6px;
  }

  .spacer {
    flex: 1;
  }
</style>
