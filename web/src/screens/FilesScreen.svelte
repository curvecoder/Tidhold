<script lang="ts">
  import { apiPath, type ApiClient } from '../lib/api'
  import type { FileEntry, FolderListing } from '../lib/contracts'
  import { breadcrumbs, joinPath, listUrl } from '../lib/files'
  import { onSubmit } from '../lib/forms'
  import { hrefOf } from '../lib/router'
  import { Task } from '../lib/task.svelte'
  import EntryRow from '../components/EntryRow.svelte'
  import ErrorText from '../components/ErrorText.svelte'
  import UploadQueue from '../components/UploadQueue.svelte'

  let { api, path }: { api: ApiClient; path: string } = $props()

  let listing = $state<FolderListing | null>(null)
  let folderName = $state('')
  let queue = $state<ReturnType<typeof UploadQueue> | null>(null)
  const loading = new Task()
  const acting = new Task()

  async function load() {
    await loading.run(async () => {
      listing = await api.get<FolderListing>(listUrl(path))
    })
  }

  $effect(() => {
    void path
    listing = null
    void load()
  })

  async function createFolder() {
    if (await acting.run(() => api.post('/api/files/folders', { path: joinPath(path, folderName.trim()) }))) {
      folderName = ''
      await load()
    }
  }

  function change(entry: FileEntry) {
    return (request: { kind: 'move'; to: string } | { kind: 'delete' }) =>
      acting.run(async () => {
        const from = joinPath(path, entry.name)
        if (request.kind === 'move') {
          await api.post('/api/files/move', { from, to: request.to })
        } else {
          await api.delete(`${apiPath('files')}?path=${encodeURIComponent(from)}`)
        }

        await load()
      })
  }

  function chooseFiles(event: Event) {
    const input = event.currentTarget as HTMLInputElement
    if (input.files !== null && input.files.length > 0) {
      queue?.add([...input.files])
    }

    input.value = ''
  }
</script>

<h3>Your files</h3>
<nav aria-label="Folder path" class="crumbs">
  <a href={hrefOf({ name: 'files', path: '' })} aria-current={path === '' ? 'page' : undefined}>Home</a>
  {#each breadcrumbs(path) as crumb (crumb.path)}
    <span aria-hidden="true">/</span>
    <a href={hrefOf({ name: 'files', path: crumb.path })} aria-current={crumb.path === path ? 'page' : undefined}>{crumb.name}</a>
  {/each}
</nav>

<section class="card toolbar">
  <form class="inline" onsubmit={onSubmit(createFolder)}>
    <label>
      Folder name
      <input bind:value={folderName} required />
    </label>
    <button type="submit" disabled={acting.busy}>Create folder</button>
  </form>
  <label class="upload">
    Upload files
    <input type="file" multiple onchange={chooseFiles} />
  </label>
</section>

<UploadQueue bind:this={queue} {api} folder={path} onUploaded={load} />

<ErrorText message={acting.error} />
<ErrorText message={loading.error} />

{#if listing !== null}
  {#if listing.entries.length === 0}
    <p class="muted">This folder is empty.</p>
  {:else}
    <table aria-label="Files">
      <thead>
        <tr><th scope="col">Name</th><th scope="col">Size</th><th scope="col">Modified</th><th scope="col">Actions</th></tr>
      </thead>
      <tbody>
        {#each listing.entries as entry (entry.name)}
          <EntryRow folder={path} {entry} onChange={change(entry)} />
        {/each}
      </tbody>
    </table>
    {#if listing.truncated}
      <p class="muted">This folder holds more items than one page shows; only the first {listing.entries.length} are listed.</p>
    {/if}
  {/if}
{:else if !loading.error}
  <p class="muted">Loading…</p>
{/if}

<style>
  .crumbs {
    display: flex;
    flex-wrap: wrap;
    gap: 0.4rem;
    margin-bottom: 1rem;
  }

  .crumbs a[aria-current='page'] {
    font-weight: 600;
    color: inherit;
    text-decoration: none;
  }

  .toolbar {
    display: flex;
    flex-wrap: wrap;
    align-items: end;
    justify-content: space-between;
    gap: 1rem;
  }
</style>
