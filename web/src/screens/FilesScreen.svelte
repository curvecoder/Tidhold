<script lang="ts">
  import { apiPath, type ApiClient } from '../lib/api'
  import type { FileEntry, FolderListing, PreviewCapabilities } from '../lib/contracts'
  import { breadcrumbs, canWrite, joinPath, listUrl, spaceQuery } from '../lib/files'
  import { onSubmit } from '../lib/forms'
  import { hasExtension } from '../lib/previews'
  import { hrefOf } from '../lib/router'
  import { Task } from '../lib/task.svelte'
  import EntryRow from '../components/EntryRow.svelte'
  import ErrorText from '../components/ErrorText.svelte'
  import LinkPanel from '../components/LinkPanel.svelte'
  import SharePanel from '../components/SharePanel.svelte'
  import UploadQueue from '../components/UploadQueue.svelte'

  let { api, path, share }: { api: ApiClient; path: string; share?: string } = $props()

  let listing = $state<FolderListing | null>(null)
  let folderName = $state('')
  let queue = $state<ReturnType<typeof UploadQueue> | null>(null)
  let sharing = $state<string | null>(null)
  let linking = $state<{ path: string; name: string; isFolder: boolean } | null>(null)
  const writable = $derived(listing !== null && canWrite(listing.access))
  let capabilities = $state<PreviewCapabilities>({ thumbnailExtensions: [], previewExtensions: [] })
  const loading = new Task()
  const acting = new Task()

  async function load() {
    await loading.run(async () => {
      listing = await api.get<FolderListing>(listUrl(path, share))
    })
  }

  // Without the lists, files simply keep their names and have no Preview button; the folder still loads.
  $effect(() => {
    void api.get<PreviewCapabilities>('/api/previews/capabilities').then(
      (result) => (capabilities = result),
      () => undefined,
    )
  })

  $effect(() => {
    void path
    void share
    listing = null
    sharing = null
    linking = null
    void load()
  })

  async function createFolder() {
    if (await acting.run(() => api.post(`/api/files/folders${spaceQuery(share, '?')}`, { path: joinPath(path, folderName.trim()) }))) {
      folderName = ''
      await load()
    }
  }

  function change(entry: FileEntry) {
    return (request: { kind: 'move'; to: string } | { kind: 'delete' }) =>
      acting.run(async () => {
        const from = joinPath(path, entry.name)
        if (request.kind === 'move') {
          await api.post(`/api/files/move${spaceQuery(share, '?')}`, { from, to: request.to })
        } else {
          await api.delete(`${apiPath('files')}?path=${encodeURIComponent(from)}${spaceQuery(share, '&')}`)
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

<h3>{share === undefined ? 'Your files' : 'Shared folder'}</h3>
<nav aria-label="Folder path" class="crumbs">
  {#if share !== undefined}
    <a href={hrefOf({ name: 'shared' })}>Shared</a>
    <span aria-hidden="true">/</span>
  {/if}
  <a href={hrefOf({ name: 'files', path: '', share })} aria-current={path === '' ? 'page' : undefined}>{share === undefined ? 'Home' : 'Top'}</a>
  {#each breadcrumbs(path) as crumb (crumb.path)}
    <span aria-hidden="true">/</span>
    <a href={hrefOf({ name: 'files', path: crumb.path, share })} aria-current={crumb.path === path ? 'page' : undefined}>{crumb.name}</a>
  {/each}
</nav>

{#if listing !== null && !writable}
  <p class="muted">You can view and download in this folder; changes are not allowed.</p>
{/if}

{#if sharing !== null}
  <SharePanel {api} target={{ path: sharing }} isOwner={true} onClose={() => (sharing = null)} />
{/if}

{#if linking !== null}
  <LinkPanel {api} path={linking.path} name={linking.name} isFolder={linking.isFolder} onClose={() => (linking = null)} />
{/if}

{#if writable}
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

{/if}

<UploadQueue bind:this={queue} {api} folder={path} {share} onUploaded={load} />

<ErrorText message={acting.error} />
<ErrorText message={loading.error} />

{#if listing !== null}
  {#if listing.entries.length === 0}
    <p class="muted">This folder is empty.</p>
  {:else}
    <table aria-label="Files" class="files">
      <thead>
        <tr><th scope="col">Name</th><th scope="col" class="detail">Size</th><th scope="col" class="detail">Modified</th><th scope="col">Actions</th></tr>
      </thead>
      <tbody>
        {#each listing.entries as entry (entry.name)}
          <EntryRow
            folder={path}
            {entry}
            {share}
            canWrite={writable}
            onChange={change(entry)}
            hasThumbnail={!entry.isFolder && hasExtension(entry.name, capabilities.thumbnailExtensions)}
            hasPreview={!entry.isFolder && hasExtension(entry.name, capabilities.previewExtensions)}
            onShare={listing.access === 'owner' && share === undefined ? () => (sharing = joinPath(path, entry.name)) : undefined}
            onLink={listing.access === 'owner' && share === undefined
              ? () => (linking = { path: joinPath(path, entry.name), name: entry.name, isFolder: entry.isFolder })
              : undefined}
          />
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
