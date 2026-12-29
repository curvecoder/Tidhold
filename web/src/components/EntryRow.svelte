<script lang="ts">
  import type { FileEntry } from '../lib/contracts'
  import { archiveUrl, contentUrl, formatSize, joinPath } from '../lib/files'
  import { formatDateTime, onSubmit } from '../lib/forms'
  import { previewUrl } from '../lib/previews'
  import { t } from '../lib/i18n.svelte'
  import { kindOf } from '../lib/kinds'
  import { hrefOf } from '../lib/router'
  import KindIcon from './KindIcon.svelte'
  import Thumbnail from './Thumbnail.svelte'
  import Eye from '@lucide/svelte/icons/eye'
  import FilePen from '@lucide/svelte/icons/file-pen'
  import FolderDown from '@lucide/svelte/icons/folder-down'
  import FolderInput from '@lucide/svelte/icons/folder-input'
  import History from '@lucide/svelte/icons/history'
  import ListMusic from '@lucide/svelte/icons/list-music'
  import ListPlus from '@lucide/svelte/icons/list-plus'
  import Link from '@lucide/svelte/icons/link'
  import Pencil from '@lucide/svelte/icons/pencil'
  import Shield from '@lucide/svelte/icons/shield'
  import ShieldCheck from '@lucide/svelte/icons/shield-check'
  import Trash from '@lucide/svelte/icons/trash-2'
  import Users from '@lucide/svelte/icons/users'
  import type { Question } from '../lib/questions.svelte'

  type Change = { kind: 'move'; to: string } | { kind: 'delete' }

  let {
    folder,
    entry,
    share,
    canWrite,
    deleting = false,
    kept = false,
    guarded = false,
    onProtect,
    onChange,
    onMove,
    onAsk,
    onShare,
    onLink,
    onVersions,
    onEdit,
    hasThumbnail = false,
    hasPreview = false,
    onOpen,
    onPreview,
    onPlayFolder,
    onEnqueue,
  }: {
    folder: string
    entry: FileEntry
    share?: string
    /** Whether the entry can be renamed, moved, deleted and shared. */
    canWrite: boolean
    /** Whether the entry is on its way to the trash: its actions make room for a word about it. */
    deleting?: boolean
    /** Whether a protected folder holds the entry: it can be neither renamed, moved nor deleted (ADR 0076). */
    kept?: boolean
    /** Whether the entry is itself a protected folder. */
    guarded?: boolean
    /** Protects the folder. Given only for one that can be. */
    onProtect?: () => void
    onChange: (change: Change) => Promise<boolean>
    /** Opens the folder picker of the screen: a row of the table cannot hold a dialog. */
    onMove: () => void
    /** Asks the question in the screen's dialog before a change that cannot be taken back from the row. */
    onAsk: (question: Question) => void
    onShare?: () => void
    onLink?: () => void
    onVersions?: () => void
    /** Opens the file in the text editor. Given only for a file the editor can open. */
    onEdit?: () => void
    hasThumbnail?: boolean
    hasPreview?: boolean
    /** Opens the file in the viewer, or plays a song in the player bar, instead of downloading it. */
    onOpen?: () => void
    /** Shows the document inside Tidhold instead of a new tab of the browser. */
    onPreview?: () => void
    /** Plays the songs of the folder, from this one. */
    onPlayFolder?: () => void
    /** Adds the song at the end of the player's queue. */
    onEnqueue?: () => void
  } = $props()

  function open(event: MouseEvent) {
    if (onOpen !== undefined) {
      event.preventDefault()
      onOpen()
    }
  }

  function preview(event: MouseEvent) {
    if (onPreview !== undefined) {
      event.preventDefault()
      onPreview()
    }
  }

  const glyph = { size: 16, strokeWidth: 1.75, 'aria-hidden': true } as const
  // Only short extensions make a label. A long tail after a dot is part of the name, not a type.
  const extension = $derived.by(() => {
    const dot = entry.name.lastIndexOf('.')
    const tail = dot > 0 ? entry.name.slice(dot + 1).toLowerCase() : ''
    return tail.length <= 5 ? tail : ''
  })


  let editing = $state(false)
  let value = $state('')
  const path = $derived(joinPath(folder, entry.name))

  function startRename() {
    editing = true
    value = entry.name
  }

  async function save() {
    if (await onChange({ kind: 'move', to: joinPath(folder, value.trim()) })) {
      editing = false
    }
  }

  // A row of the table cannot hold a dialog: the screen shows the question above the table.
  function remove() {
    const what = entry.isFolder ? t('entry.folder-and-contents', { name: entry.name }) : entry.name
    const trash = share === undefined ? t('entry.your-trash') : t('entry.sharer-trash')
    onAsk({
      title: t('entry.delete-confirm', { what }),
      message: t('entry.delete-detail', { trash }),
      confirmLabel: t('entry.delete'),
      danger: true,
      run: () => onChange({ kind: 'delete' }),
    })
  }
</script>

<tr>
  <td class="name">
    <div class="entry">
      {#if entry.isFolder}
        <a href={hrefOf({ name: 'files', path, share })}>
          <KindIcon kind="folder" />
          <span class="entry-name">{entry.name}</span>
        </a>
        {#if guarded}
          <span class="guarded" title={t('entry.protected')}><ShieldCheck {...glyph} /><span class="visually-hidden">{t('entry.protected')}</span></span>
        {/if}
      {:else}
        <a href={contentUrl(path, share)} download={onOpen === undefined ? entry.name : undefined} onclick={open}>
          {#if hasThumbnail}
            <Thumbnail {path} {share} class="thumbnail tile">
              {#snippet fallback()}<KindIcon kind={kindOf(entry.name, false)} />{/snippet}
            </Thumbnail>
          {:else}
            <KindIcon kind={kindOf(entry.name, false)} />
          {/if}
          <span class="entry-name">{entry.name}</span>
        </a>
        {#if extension !== ''}
          <span class="label-tag extension" aria-hidden="true">{extension}</span>
        {/if}
      {/if}
    </div>
    <span class="details figure">{entry.size === null ? '' : `${formatSize(entry.size)} · `}{formatDateTime(entry.modifiedAt)}</span>
  </td>
  <td class="detail size figure">{entry.size === null ? '' : formatSize(entry.size)}</td>
  <td class="detail figure">{formatDateTime(entry.modifiedAt)}</td>
  <td class="row-actions">
    {#if deleting}
      <span class="deleting">{t('entry.deleting')}</span>
    {:else if !editing && (canWrite || hasPreview || entry.isFolder || onVersions !== undefined || onEdit !== undefined || onEnqueue !== undefined)}
      <div class="actions">
        {#if onPlayFolder !== undefined}
          <button type="button" class="icon" onclick={onPlayFolder} aria-label={t('entry.play-folder-label', { name: entry.name })} title={t('entry.play-folder')}><ListMusic {...glyph} /></button>
        {/if}
        {#if onEnqueue !== undefined}
          <button type="button" class="icon" onclick={onEnqueue} aria-label={t('entry.enqueue-label', { name: entry.name })} title={t('entry.enqueue')}><ListPlus {...glyph} /></button>
        {/if}
        {#if entry.isFolder}
          <a class="button icon" href={archiveUrl(path, share)} download aria-label={t('entry.download-zip-label', { name: entry.name })} title={t('entry.download-zip')}><FolderDown {...glyph} /></a>
        {/if}
        {#if hasPreview}
          <a class="button icon" href={previewUrl(path, share)} target="_blank" rel="noopener" onclick={preview} aria-label={t('entry.preview-label', { name: entry.name })} title={t('entry.preview')}><Eye {...glyph} /></a>
        {/if}
        {#if onEdit !== undefined}
          <button type="button" class="icon" onclick={onEdit} aria-label={t('entry.edit-label', { name: entry.name })} title={t('entry.edit')}><FilePen {...glyph} /></button>
        {/if}
        {#if onVersions !== undefined && !entry.isFolder}
          <button type="button" class="icon" onclick={onVersions} aria-label={t('entry.versions-label', { name: entry.name })} title={t('entry.versions')}><History {...glyph} /></button>
        {/if}
        {#if canWrite}
          {#if onShare !== undefined}
            <button type="button" class="icon" onclick={onShare} aria-label={t('entry.share-label', { name: entry.name })} title={t('entry.share')}><Users {...glyph} /></button>
          {/if}
          {#if onLink !== undefined}
            <button type="button" class="icon" onclick={onLink} aria-label={t('entry.link-label', { name: entry.name })} title={t('entry.link')}><Link {...glyph} /></button>
          {/if}
          {#if onProtect !== undefined}
            <button type="button" class="icon" onclick={onProtect} aria-label={t('entry.protect-label', { name: entry.name })} title={t('entry.protect')}><Shield {...glyph} /></button>
          {/if}
          {#if !kept}
            <button type="button" class="icon" onclick={startRename} aria-label={t('entry.rename-label', { name: entry.name })} title={t('entry.rename')}><Pencil {...glyph} /></button>
            <button type="button" class="icon" onclick={onMove} aria-label={t('entry.move-label', { name: entry.name })} title={t('entry.move')}><FolderInput {...glyph} /></button>
            <button type="button" class="icon danger" onclick={remove} aria-label={t('entry.delete-label', { name: entry.name })} title={t('entry.delete')}><Trash {...glyph} /></button>
          {/if}
        {/if}
      </div>
    {:else if editing}
      <form class="inline" onsubmit={onSubmit(save)}>
        <label>
          {t('entry.new-name', { name: entry.name })}
          <input bind:value required />
        </label>
        <button type="submit">{t('entry.rename')}</button>
        <button type="button" class="secondary" onclick={() => (editing = false)}>{t('entry.cancel')}</button>
      </form>
    {/if}
  </td>
</tr>

<style>
  .entry {
    display: flex;
    align-items: center;
    gap: 12px;
    min-width: 0;
  }

  .entry a {
    display: inline-flex;
    align-items: center;
    gap: 12px;
    min-width: 0;
    color: var(--text);
    font-weight: 500;
    text-decoration: none;
  }

  .entry-name {
    min-width: 0;
    overflow-wrap: anywhere;
  }

  .entry a:hover .entry-name {
    color: var(--accent);
    text-decoration: underline;
  }

  /* KindIcon draws the tile too. It is a child component, so the rule reaches it through :global. */
  .entry :global(.tile) {
    display: inline-grid;
    place-items: center;
    flex: none;
    width: 40px;
    height: 40px;
    border-radius: var(--radius-control);
  }

  .entry :global(img.tile) {
    object-fit: cover;
    background: var(--sunken);
  }

  .guarded {
    display: inline-flex;
    flex: none;
    color: var(--accent);
  }

  .details {
    display: none;
    margin: 4px 0 0 52px;
    font-size: 12px;
  }

  .size {
    text-align: right;
  }

  .row-actions .actions {
    justify-content: flex-end;
    flex-wrap: nowrap;
    gap: 4px;
  }

  .row-actions form {
    justify-content: flex-end;
  }

  .deleting {
    display: block;
    color: var(--muted);
    font-size: 14px;
    text-align: right;
  }

  @media (max-width: 40rem) {
    .detail {
      display: none;
    }

    .details {
      display: block;
    }

    .extension {
      display: none;
    }

    .deleting {
      padding-left: 52px;
      text-align: left;
    }

    /* A phone has no room for a column of actions: they go on their own line under the name. */
    tr {
      display: flex;
      flex-wrap: wrap;
      border-bottom: 1px solid var(--border);
    }

    td {
      border-bottom: none;
    }

    td.name {
      flex: 1 1 100%;
      padding-bottom: 0;
    }

    td.row-actions {
      flex: 1 1 100%;
      padding-top: 0;
    }

    .row-actions .actions,
    .row-actions form {
      justify-content: flex-start;
      flex-wrap: wrap;
      padding-left: 44px;
    }
  }
</style>
