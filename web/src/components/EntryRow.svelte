<script lang="ts">
  import type { FileEntry } from '../lib/contracts'
  import { contentUrl, formatSize, joinPath } from '../lib/files'
  import { formatDateTime, onSubmit } from '../lib/forms'
  import { hrefOf } from '../lib/router'

  type Change = { kind: 'move'; to: string } | { kind: 'delete' }

  let { folder, entry, onChange }: { folder: string; entry: FileEntry; onChange: (change: Change) => Promise<boolean> } = $props()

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
    if (confirm(`Delete ${what}? This cannot be undone.`)) {
      await onChange({ kind: 'delete' })
    }
  }
</script>

<tr>
  <td>
    {#if entry.isFolder}
      <a href={hrefOf({ name: 'files', path })}>{entry.name}/</a>
    {:else}
      <a href={contentUrl(path)} download={entry.name}>{entry.name}</a>
    {/if}
  </td>
  <td>{entry.size === null ? '' : formatSize(entry.size)}</td>
  <td>{formatDateTime(entry.modifiedAt)}</td>
  <td>
    {#if editing === null}
      <div class="actions">
        <button type="button" class="secondary" onclick={() => start('rename')} aria-label={`Rename ${entry.name}`}>Rename</button>
        <button type="button" class="secondary" onclick={() => start('move')} aria-label={`Move ${entry.name}`}>Move</button>
        <button type="button" class="danger" onclick={remove} aria-label={`Delete ${entry.name}`}>Delete</button>
      </div>
    {:else}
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
