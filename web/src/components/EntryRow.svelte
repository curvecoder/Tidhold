<script lang="ts">
  import type { FileEntry } from '../lib/contracts'
  import { contentUrl, formatSize, joinPath } from '../lib/files'
  import { formatDateTime, onSubmit } from '../lib/forms'
  import { previewUrl, thumbnailUrl } from '../lib/previews'
  import { hrefOf } from '../lib/router'
  import Eye from '@lucide/svelte/icons/eye'
  import File from '@lucide/svelte/icons/file'
  import Folder from '@lucide/svelte/icons/folder'
  import FolderInput from '@lucide/svelte/icons/folder-input'
  import Link from '@lucide/svelte/icons/link'
  import Pencil from '@lucide/svelte/icons/pencil'
  import Trash from '@lucide/svelte/icons/trash-2'
  import Users from '@lucide/svelte/icons/users'

  type Change = { kind: 'move'; to: string } | { kind: 'delete' }

  let {
    folder,
    entry,
    share,
    canWrite,
    onChange,
    onShare,
    onLink,
    hasThumbnail = false,
    hasPreview = false,
  }: {
    folder: string
    entry: FileEntry
    share?: string
    canWrite: boolean
    onChange: (change: Change) => Promise<boolean>
    onShare?: () => void
    onLink?: () => void
    hasThumbnail?: boolean
    hasPreview?: boolean
  } = $props()

  const glyph = { size: 16, strokeWidth: 1.75, 'aria-hidden': true } as const
  // Only short extensions make a label; a long tail after a dot is part of the name, not a type.
  const extension = $derived.by(() => {
    const dot = entry.name.lastIndexOf('.')
    const tail = dot > 0 ? entry.name.slice(dot + 1).toLowerCase() : ''
    return tail.length <= 5 ? tail : ''
  })

  let thumbnailFailed = $state(false)

  let editing = $state<'rename' | 'move' | null>(null)
  let value = $state('')
  const path = $derived(joinPath(folder, entry.name))

  function start(kind: 'rename' | 'move') {
    editing = kind
    value = kind === 'rename' ? entry.name : folder
  }

  async function save() {
    const to = editing === 'rename' ? joinPath(folder, value.trim()) : joinPath(value.trim().replace(/^\/+|\/+$/g, ''), entry.name)
    if (await onChange({ kind: 'move', to })) {
      editing = null
    }
  }

  async function remove() {
    const what = entry.isFolder ? `the folder ${entry.name} and everything in it` : entry.name
    const owner = share === undefined ? '' : ' It belongs to the person who shared it with you.'
    if (confirm(`Delete ${what}? This cannot be undone.${owner}`)) {
      await onChange({ kind: 'delete' })
    }
  }
</script>

<tr>
  <td class="name">
    <div class="entry">
      {#if entry.isFolder}
        <a href={hrefOf({ name: 'files', path, share })}>
          <span class="tile folder" aria-hidden="true"><Folder size={18} strokeWidth={1.75} /></span>
          <span class="entry-name">{entry.name}</span>
        </a>
      {:else}
        <a href={contentUrl(path, share)} download={entry.name}>
          {#if hasThumbnail && !thumbnailFailed}
            <!-- The server answers 415 or 503 when it has no thumbnail; the plain tile stays then. -->
            <img class="thumbnail tile" src={thumbnailUrl(path, share)} alt="" loading="lazy" onerror={() => (thumbnailFailed = true)} />
          {:else}
            <span class="tile" aria-hidden="true"><File size={18} strokeWidth={1.75} /></span>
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
    {#if editing === null && (canWrite || hasPreview)}
      <div class="actions">
        {#if hasPreview}
          <a class="button icon" href={previewUrl(path, share)} target="_blank" rel="noopener" aria-label={`Preview ${entry.name}`} title="Preview"><Eye {...glyph} /></a>
        {/if}
        {#if canWrite}
          {#if onShare !== undefined && entry.isFolder}
            <button type="button" class="icon" onclick={onShare} aria-label={`Share ${entry.name}`} title="Share with people"><Users {...glyph} /></button>
          {/if}
          {#if onLink !== undefined}
            <button type="button" class="icon" onclick={onLink} aria-label={`Public link to ${entry.name}`} title="Public link"><Link {...glyph} /></button>
          {/if}
          <button type="button" class="icon" onclick={() => start('rename')} aria-label={`Rename ${entry.name}`} title="Rename"><Pencil {...glyph} /></button>
          <button type="button" class="icon" onclick={() => start('move')} aria-label={`Move ${entry.name}`} title="Move"><FolderInput {...glyph} /></button>
          <button type="button" class="icon danger" onclick={remove} aria-label={`Delete ${entry.name}`} title="Delete"><Trash {...glyph} /></button>
        {/if}
      </div>
    {:else if editing !== null}
      <form class="inline" onsubmit={onSubmit(save)}>
        <label>
          {editing === 'rename' ? `New name for ${entry.name}` : `Folder to move ${entry.name} to (empty for your home)`}
          <input bind:value required={editing === 'rename'} />
        </label>
        <button type="submit">{editing === 'rename' ? 'Rename' : 'Move'}</button>
        <button type="button" class="secondary" onclick={() => (editing = null)}>Cancel</button>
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

  .tile {
    display: inline-grid;
    place-items: center;
    flex: none;
    width: 40px;
    height: 40px;
    border-radius: var(--radius-control);
    background: var(--sunken);
    color: var(--secondary);
  }

  .tile.folder {
    background: var(--accent-soft);
    color: var(--accent);
  }

  img.tile {
    object-fit: cover;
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
