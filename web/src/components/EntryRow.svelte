<script lang="ts">
  import type { FileEntry } from '../lib/contracts'
  import { contentUrl, formatSize, joinPath } from '../lib/files'
  import { formatDateTime, onSubmit } from '../lib/forms'
  import { previewUrl, thumbnailUrl } from '../lib/previews'
  import { hrefOf } from '../lib/router'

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
    {#if entry.isFolder}
      <a href={hrefOf({ name: 'files', path, share })}>{entry.name}/</a>
    {:else}
      <a href={contentUrl(path, share)} download={entry.name} class="file">
        {#if hasThumbnail && !thumbnailFailed}
          <!-- The server answers 415 or 503 when it has no thumbnail; the name alone stays then. -->
          <img class="thumbnail" src={thumbnailUrl(path, share)} alt="" loading="lazy" onerror={() => (thumbnailFailed = true)} />
        {/if}
        <span>{entry.name}</span>
      </a>
    {/if}
    <span class="details muted">{entry.size === null ? '' : `${formatSize(entry.size)} · `}{formatDateTime(entry.modifiedAt)}</span>
  </td>
  <td class="detail">{entry.size === null ? '' : formatSize(entry.size)}</td>
  <td class="detail">{formatDateTime(entry.modifiedAt)}</td>
  <td>
    {#if editing === null && (canWrite || hasPreview)}
      <div class="actions">
        {#if hasPreview}
          <a class="button secondary" href={previewUrl(path, share)} target="_blank" rel="noopener" aria-label={`Preview ${entry.name}`}>Preview</a>
        {/if}
      {#if canWrite}
        {#if onShare !== undefined && entry.isFolder}
          <button type="button" class="secondary" onclick={onShare} aria-label={`Share ${entry.name}`}>Share</button>
        {/if}
        {#if onLink !== undefined}
          <button type="button" class="secondary" onclick={onLink} aria-label={`Public link to ${entry.name}`}>Link</button>
        {/if}
        <button type="button" class="secondary" onclick={() => start('rename')} aria-label={`Rename ${entry.name}`}>Rename</button>
        <button type="button" class="secondary" onclick={() => start('move')} aria-label={`Move ${entry.name}`}>Move</button>
        <button type="button" class="danger" onclick={remove} aria-label={`Delete ${entry.name}`}>Delete</button>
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
