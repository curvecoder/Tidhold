<script lang="ts">
  import { apiPath, type ApiClient } from '../lib/api'
  import type { FileEntry, FolderListing, PreviewCapabilities } from '../lib/contracts'
  import { canEditText, type TextEditorCapabilities } from '../lib/texts'
  import type { Uploads } from '../lib/uploads.svelte'
  import { folderTracks, type Player, type TrackSource } from '../lib/player.svelte'
  import { archiveUrl, breadcrumbs, canWrite, contentUrl, joinPath, listUrl, spaceQuery } from '../lib/files'
  import { treeFromEntries, treeFromInput, type DroppedEntry } from '../lib/folders'
  import { onSubmit } from '../lib/forms'
  import { t, tn } from '../lib/i18n.svelte'
  import { kindOf } from '../lib/kinds'
  import { mediaKind, readView, viewStorageKey, type FilesView, type MediaItem } from '../lib/media'
  import { hasExtension, thumbnailUrl } from '../lib/previews'
  import { hrefOf } from '../lib/router'
  import { Task } from '../lib/task.svelte'
  import ChevronRight from '@lucide/svelte/icons/chevron-right'
  import LayoutGrid from '@lucide/svelte/icons/layout-grid'
  import List from '@lucide/svelte/icons/list'
  import FolderOpen from '@lucide/svelte/icons/folder-open'
  import FolderPlus from '@lucide/svelte/icons/folder-plus'
  import FolderDown from '@lucide/svelte/icons/folder-down'
  import FolderUp from '@lucide/svelte/icons/folder-up'
  import Upload from '@lucide/svelte/icons/upload'
  import Images from '@lucide/svelte/icons/images'
  import EntryRow from '../components/EntryRow.svelte'
  import ErrorText from '../components/ErrorText.svelte'
  import KindIcon from '../components/KindIcon.svelte'
  import MediaViewer from '../components/MediaViewer.svelte'
  import LinkPanel from '../components/LinkPanel.svelte'
  import SharePanel from '../components/SharePanel.svelte'
  import VersionsPanel from '../components/VersionsPanel.svelte'
  import TextEditor from '../components/TextEditor.svelte'

  let { api, uploads, player, path, share }: { api: ApiClient; uploads: Uploads; player: Player; path: string; share?: string } = $props()

  let listing = $state<FolderListing | null>(null)
  let folderName = $state('')
  let sharing = $state<string | null>(null)
  let linking = $state<{ path: string; name: string; isFolder: boolean } | null>(null)
  let versioning = $state<{ path: string; name: string } | null>(null)
  let editing = $state<{ path: string; name: string } | null>(null)
  let editor = $state<TextEditorCapabilities>({ extensions: [], maximumBytes: 0 })
  const writable = $derived(listing !== null && canWrite(listing.access))
  let capabilities = $state<PreviewCapabilities>({ thumbnailExtensions: [], previewExtensions: [], mediaTypes: {} })
  let view = $state<FilesView>(readView(localStorage.getItem(viewStorageKey)))
  let viewing = $state<number | null>(null)
  // Photos and videos of the folder, in its order: the viewer moves through them only. Music goes to the player bar.
  const media = $derived<MediaItem[]>(
    (listing?.entries ?? []).flatMap((entry) => {
      const kind = entry.isFolder ? null : mediaKind(entry.name, capabilities.mediaTypes)
      return kind === null || kind === 'audio' ? [] : [{ name: entry.name, path: joinPath(path, entry.name), kind }]
    }),
  )
  // The songs of the folder, named after it on the lock screen and in the player bar.
  const album = $derived(breadcrumbs(path).at(-1)?.name ?? (share === undefined ? t('files.home') : t('files.top')))
  const tracks = $derived<TrackSource[]>(folderTracks(listing?.entries ?? [], path, album, capabilities.mediaTypes, share))

  function trackOf(entry: FileEntry): number {
    return entry.isFolder ? -1 : tracks.findIndex((track) => track.name === entry.name)
  }

  function choose(next: FilesView) {
    view = next
    localStorage.setItem(viewStorageKey, next)
  }

  // A photo or a video opens in the viewer. A song starts in the player bar, which stays while the user moves on.
  function opener(entry: FileEntry): (() => void) | undefined {
    const track = trackOf(entry)
    if (track >= 0) {
      return () => player.play(tracks[track])
    }

    const index = entry.isFolder ? -1 : media.findIndex((item) => item.name === entry.name)
    return index < 0 ? undefined : () => (viewing = index)
  }
  const loading = new Task()
  const acting = new Task()

  async function load() {
    await loading.run(async () => {
      listing = await api.get<FolderListing>(listUrl(path, share))
    })
  }

  // The listing follows the uploads once per batch: reloading it after each of thousands of files would double the
  // requests and run into the server's request limit.
  let seenBatches: number | undefined
  $effect(() => {
    const finished = uploads.finishedBatches
    if (seenBatches !== undefined && finished !== seenBatches) {
      void load()
    }

    seenBatches = finished
  })

  // Without the lists, files simply keep their names and have no Preview button. The folder still loads.
  $effect(() => {
    void api.get<PreviewCapabilities>('/api/previews/capabilities').then(
      (result) => (capabilities = result),
      () => undefined,
    )
  })

  // Without the list, no file has an Edit button. The folder still loads.
  $effect(() => {
    void api.get<TextEditorCapabilities>('/api/files/editor').then(
      (result) => (editor = result),
      () => undefined,
    )
  })

  $effect(() => {
    void path
    void share
    listing = null
    sharing = null
    linking = null
    versioning = null
    editing = null
    viewing = null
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
      void uploads.add(treeFromInput(input.files), path, share)
    }

    input.value = ''
  }

  let dropping = $state(false)

  function dragOver(event: DragEvent) {
    if (!writable || !(event.dataTransfer?.types.includes('Files') ?? false)) {
      return
    }

    event.preventDefault()
    dropping = true
  }

  async function drop(event: DragEvent) {
    dropping = false
    if (!writable || event.dataTransfer === null) {
      return
    }

    event.preventDefault()
    // The entries must be taken during the event: the browser empties the transfer once the handler returns.
    const entries = [...event.dataTransfer.items].map((item) => item.webkitGetAsEntry()).filter((entry) => entry !== null)
    const files = [...event.dataTransfer.files]
    await acting.run(async () => {
      const tree = entries.length > 0 ? await treeFromEntries(entries as DroppedEntry[]) : treeFromInput(files)
      void uploads.add(tree, path, share)
    })
  }
</script>

<!-- The whole screen takes dropped files and folders. The outline shows where they will go. -->
<div class="drop-area" role="region" aria-label={t('files.drop-label')} data-dropping={dropping} ondragover={dragOver} ondragleave={() => (dropping = false)} ondrop={drop}>
<div class="heading">
  <div>
    <h2>{share === undefined ? t('files.title') : t('files.shared-title')}</h2>
    <nav aria-label={t('files.path')} class="crumbs">
      {#if share !== undefined}
        <a href={hrefOf({ name: 'shared' })}>{t('files.shared')}</a>
        <ChevronRight size={14} strokeWidth={1.75} aria-hidden="true" />
      {/if}
      <a href={hrefOf({ name: 'files', path: '', share })} aria-current={path === '' ? 'page' : undefined}>{share === undefined ? t('files.home') : t('files.top')}</a>
      {#each breadcrumbs(path) as crumb (crumb.path)}
        <ChevronRight size={14} strokeWidth={1.75} aria-hidden="true" />
        <a href={hrefOf({ name: 'files', path: crumb.path, share })} aria-current={crumb.path === path ? 'page' : undefined}>{crumb.name}</a>
      {/each}
    </nav>
  </div>

  <div class="toolbar">
    {#if writable}
      <form class="inline" onsubmit={onSubmit(createFolder)}>
        <label>
          <span class="visually-hidden">{t('files.folder-name')}</span>
          <input bind:value={folderName} required placeholder={t('files.folder-name')} />
        </label>
        <button type="submit" class="secondary" disabled={acting.busy}><FolderPlus size={16} strokeWidth={1.75} aria-hidden="true" />{t('files.create-folder')}</button>
      </form>
      <label class="button upload">
        <Upload size={16} strokeWidth={1.75} aria-hidden="true" />{t('files.upload-files')}
        <input class="visually-hidden" type="file" multiple onchange={chooseFiles} />
      </label>
      <!-- On a phone, this picker opens the gallery or the camera instead of the file browser. -->
      <label class="button upload secondary photos">
        <Images size={16} strokeWidth={1.75} aria-hidden="true" />{t('files.upload-photos')}
        <input class="visually-hidden" type="file" multiple accept="image/*,video/*" onchange={chooseFiles} />
      </label>
      <label class="button upload secondary">
        <FolderUp size={16} strokeWidth={1.75} aria-hidden="true" />{t('files.upload-folder')}
        <input class="visually-hidden" type="file" webkitdirectory onchange={chooseFiles} />
      </label>
    {/if}
    {#if listing !== null}
      <a class="button secondary" href={archiveUrl(path, share)} download>
        <FolderDown size={16} strokeWidth={1.75} aria-hidden="true" />{t('files.download-folder')}
      </a>
    {/if}
  </div>
</div>

{#if listing !== null && !writable}
  <p class="muted">{t('files.read-only')}</p>
{/if}

{#if sharing !== null}
  {#key sharing}
    <SharePanel {api} target={{ path: sharing }} isOwner={true} onClose={() => (sharing = null)} />
  {/key}
{/if}

{#if linking !== null}
  <!-- A new panel for each entry: a link shown once for one file must not stay on screen for the next. -->
  {#key linking.path}
    <LinkPanel {api} path={linking.path} name={linking.name} isFolder={linking.isFolder} onClose={() => (linking = null)} />
  {/key}
{/if}

{#if editing !== null}
  {#key editing.path}
    <TextEditor {api} path={editing.path} name={editing.name} {share} canWrite={writable} onSaved={load} onClose={() => (editing = null)} />
  {/key}
{/if}

{#if versioning !== null}
  {#key versioning.path}
    <VersionsPanel {api} path={versioning.path} name={versioning.name} {share} canWrite={writable} onRestored={load} onClose={() => (versioning = null)} />
  {/key}
{/if}

<ErrorText message={acting.error} />
<ErrorText message={loading.error} />

{#if listing !== null}
  {#if listing.entries.length === 0}
    <div class="empty">
      <FolderOpen size={28} strokeWidth={1.5} aria-hidden="true" />
      <p>{t('files.empty')}</p>
      {#if writable}
        <p class="muted">{t('files.empty-hint')}</p>
      {/if}
    </div>
  {:else}
    <div class="view-switch" role="group" aria-label={t('files.view')}>
      <button type="button" class="icon secondary" aria-pressed={view === 'list'} onclick={() => choose('list')} aria-label={t('files.view-list')} title={t('files.view-list')}><List size={16} strokeWidth={1.75} aria-hidden="true" /></button>
      <button type="button" class="icon secondary" aria-pressed={view === 'gallery'} onclick={() => choose('gallery')} aria-label={t('files.view-gallery')} title={t('files.view-gallery')}><LayoutGrid size={16} strokeWidth={1.75} aria-hidden="true" /></button>
    </div>
    {#if view === 'gallery'}
      <ul class="gallery" aria-label={t('files.gallery')}>
        {#each listing.entries as entry (entry.name)}
          {@const entryPath = joinPath(path, entry.name)}
          {@const open = opener(entry)}
          <li>
            {#if entry.isFolder}
              <a class="tile" href={hrefOf({ name: 'files', path: entryPath, share })}>
                <span class="picture"><KindIcon kind="folder" /></span>
                <span class="caption">{entry.name}</span>
              </a>
            {:else}
              <a class="tile" href={contentUrl(entryPath, share)} download={open === undefined ? entry.name : undefined} onclick={(event) => { if (open !== undefined) { event.preventDefault(); open() } }}>
                <span class="picture">
                  {#if hasExtension(entry.name, capabilities.thumbnailExtensions)}
                    <img src={thumbnailUrl(entryPath, share)} alt="" loading="lazy" />
                  {:else}
                    <KindIcon kind={kindOf(entry.name, false)} />
                  {/if}
                </span>
                <span class="caption">{entry.name}</span>
              </a>
            {/if}
          </li>
        {/each}
      </ul>
    {:else}
    <div class="listing">
    <table aria-label={t('files.table')} class="files">
      <thead>
        <tr><th scope="col">{t('files.column.name')}</th><th scope="col" class="detail size">{t('files.column.size')}</th><th scope="col" class="detail">{t('files.column.modified')}</th><th scope="col"><span class="visually-hidden">{t('files.column.actions')}</span></th></tr>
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
            onOpen={opener(entry)}
            onPlayFolder={trackOf(entry) >= 0 ? () => player.playFolder(tracks, trackOf(entry)) : undefined}
            onEnqueue={trackOf(entry) >= 0 ? () => player.enqueue(tracks[trackOf(entry)]) : undefined}
            onShare={listing.access === 'owner' && share === undefined ? () => (sharing = joinPath(path, entry.name)) : undefined}
            onVersions={() => (versioning = { path: joinPath(path, entry.name), name: entry.name })}
            onEdit={!entry.isFolder && canEditText(entry.name, entry.size, editor) ? () => (editing = { path: joinPath(path, entry.name), name: entry.name }) : undefined}
            onLink={listing.access === 'owner' && share === undefined
              ? () => (linking = { path: joinPath(path, entry.name), name: entry.name, isFolder: entry.isFolder })
              : undefined}
          />
        {/each}
      </tbody>
    </table>
    </div>
    {/if}
    {#if listing.truncated}
      <p class="muted">{tn('files.truncated', listing.entries.length)}</p>
    {/if}
  {/if}
{:else if !loading.error}
  <p class="muted">{t('files.loading')}</p>
{/if}

{#if viewing !== null && media.length > 0}
  <MediaViewer items={media} start={Math.min(viewing, media.length - 1)} {share} onClose={() => (viewing = null)} />
{/if}

</div>

<style>
  .view-switch {
    display: flex;
    justify-content: flex-end;
    gap: 4px;
    margin-bottom: 12px;
  }

  .view-switch [aria-pressed='true'] {
    background: var(--accent-soft);
    border-color: var(--border-strong);
    color: var(--text);
  }

  .gallery {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(144px, 1fr));
    gap: 12px;
    margin: 0;
    padding: 0;
    list-style: none;
  }

  .tile {
    display: flex;
    flex-direction: column;
    gap: 8px;
    color: inherit;
    text-decoration: none;
  }

  .picture {
    display: grid;
    place-items: center;
    aspect-ratio: 1;
    overflow: hidden;
    border: 1px solid var(--border);
    border-radius: var(--radius-card);
    background: var(--surface);
  }

  .picture img {
    width: 100%;
    height: 100%;
    object-fit: cover;
  }

  .tile:hover .picture,
  .tile:focus-visible .picture {
    border-color: var(--accent);
  }

  .caption {
    overflow: hidden;
    font-size: 0.875rem;
    white-space: nowrap;
    text-overflow: ellipsis;
  }

  .heading {
    display: flex;
    flex-wrap: wrap;
    align-items: end;
    justify-content: space-between;
    gap: 16px 24px;
    margin-bottom: 20px;
  }

  .heading h2 {
    margin-bottom: 4px;
  }

  .crumbs {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 4px;
    font-size: 14px;
    color: var(--muted);
  }

  .crumbs a {
    color: var(--secondary);
    text-decoration: none;
  }

  .crumbs a:hover {
    color: var(--accent);
    text-decoration: underline;
  }

  .crumbs a[aria-current='page'] {
    color: var(--text);
    font-weight: 500;
  }

  .drop-area {
    border-radius: 12px;
    outline: 2px dashed transparent;
    outline-offset: 8px;
    transition: outline-color 120ms ease-out;
  }

  .drop-area[data-dropping='true'] {
    outline-color: var(--accent);
  }

  .toolbar {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 8px;
  }

  .toolbar input {
    width: 192px;
  }

  /* The label is the visible button. The file input inside it stays reachable for keyboards and the file picker. */
  /* Positioned so the hidden input stays inside its button instead of reaching past a phone's screen. */
  label.upload {
    position: relative;
    display: inline-flex;
    flex-direction: row;
    gap: 8px;
    color: var(--accent-text);
  }

  label.upload.secondary {
    color: var(--text);
  }

  /* A computer's file browser already shows photos. The button is for touch screens, where it opens the gallery. */
  label.upload.photos {
    display: none;
  }

  @media (pointer: coarse) {
    label.upload.photos {
      display: inline-flex;
    }
  }

  label.upload:focus-within {
    outline: 2px solid var(--accent);
    outline-offset: 2px;
  }

  .listing {
    background: var(--surface);
    border: 1px solid var(--border);
    border-radius: var(--radius-card);
    overflow: hidden;
  }

  .listing :global(th:first-child),
  .listing :global(td:first-child) {
    padding-left: 16px;
  }

  .listing :global(th:last-child),
  .listing :global(td:last-child) {
    padding-right: 12px;
  }

  .listing :global(th.size) {
    text-align: right;
  }

  .empty {
    display: grid;
    justify-items: center;
    gap: 4px;
    padding: 48px 24px;
    text-align: center;
    color: var(--muted);
    background: var(--surface);
    border: 1px dashed var(--border-strong);
    border-radius: var(--radius-card);
  }

  .empty p {
    margin: 0;
    color: var(--text);
  }

  .empty p.muted {
    color: var(--muted);
    font-size: 14px;
  }

  @media (max-width: 40rem) {
    .toolbar,
    .toolbar form {
      width: 100%;
    }

    .toolbar input {
      width: 100%;
    }

    .toolbar form {
      flex-wrap: nowrap;
    }

    /* A field's own minimum width would otherwise push the button past the edge of a phone. */
    .toolbar form label {
      flex: 1;
      min-width: 0;
    }

    .listing :global(tbody tr:last-child) {
      border-bottom: none;
    }

    .listing :global(th:first-child),
    .listing :global(td:first-child) {
      padding-left: 8px;
    }

    .listing :global(.detail) {
      display: none;
    }
  }
</style>
