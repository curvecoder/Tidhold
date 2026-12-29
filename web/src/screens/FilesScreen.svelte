<script module lang="ts">
  import { LazyPart } from '../lib/lazy.svelte'

  // Panels opened from a row, fetched the first time one opens rather than with the first page.
  const linkPanel = new LazyPart(() => import('../components/LinkPanel.svelte'))
  const mediaViewer = new LazyPart(() => import('../components/MediaViewer.svelte'))
  const documentViewer = new LazyPart(() => import('../components/DocumentViewer.svelte'))
  const sharePanel = new LazyPart(() => import('../components/SharePanel.svelte'))
  const textEditor = new LazyPart(() => import('../components/TextEditor.svelte'))
  const versionsPanel = new LazyPart(() => import('../components/VersionsPanel.svelte'))
</script>

<script lang="ts">
  import { ApiError, apiPath, type ApiClient } from '../lib/api'
  import type { FileEntry, FolderListing, PreviewCapabilities, ProtectedFolderList } from '../lib/contracts'
  import { holdsLocked, isUnlocked, protectionOf, untilNextLock } from '../lib/protection'
  import { canEditText, newTextFileName, type TextEditorCapabilities } from '../lib/texts'
  import type { Uploads } from '../lib/uploads.svelte'
  import { folderTracks, type Player, type TrackSource } from '../lib/player.svelte'
  import { archiveUrl, breadcrumbs, canWrite, contentUrl, joinPath, listUrl, spaceQuery } from '../lib/files'
  import { treeFromEntries, treeFromInput, type DroppedEntry } from '../lib/folders'
  import { onSubmit } from '../lib/forms'
  import { t, tn } from '../lib/i18n.svelte'
  import { kindOf } from '../lib/kinds'
  import { mediaKind, readView, viewStorageKey, type FilesView, type MediaItem } from '../lib/media'
  import { currentDocumentEnvironment, opensInTidhold } from '../lib/documents'
  import { hasExtension, thumbnailUrl } from '../lib/previews'
  import { hrefOf } from '../lib/router'
  import { fileDeletions } from '../lib/deletions.svelte'
  import { PendingQuestion } from '../lib/questions.svelte'
  import { Task } from '../lib/task.svelte'
  import { unsavedText } from '../lib/unsaved.svelte'
  import ChevronRight from '@lucide/svelte/icons/chevron-right'
  import LayoutGrid from '@lucide/svelte/icons/layout-grid'
  import List from '@lucide/svelte/icons/list'
  import ShieldCheck from '@lucide/svelte/icons/shield-check'
  import FolderDown from '@lucide/svelte/icons/folder-down'
  import { tick } from 'svelte'
  import DeletionStatus from '../components/DeletionStatus.svelte'
  import EntryRow from '../components/EntryRow.svelte'
  import FolderPicker from '../components/FolderPicker.svelte'
  import Icon from '../components/Icon.svelte'
  import PopupMenu from '../components/PopupMenu.svelte'
  import ProtectionBanner from '../components/ProtectionBanner.svelte'
  import ErrorText from '../components/ErrorText.svelte'
  import KindIcon from '../components/KindIcon.svelte'
  import Thumbnail from '../components/Thumbnail.svelte'
  import LazyView from '../components/LazyView.svelte'
  import QuestionDialog from '../components/QuestionDialog.svelte'

  let { api, uploads, player, path, share }: { api: ApiClient; uploads: Uploads; player: Player; path: string; share?: string } = $props()
  const id = $props.id()

  let listing = $state<FolderListing | null>(null)
  let folderName = $state('')
  let sharing = $state<string | null>(null)
  let linking = $state<{ path: string; name: string; isFolder: boolean } | null>(null)
  let versioning = $state<{ path: string; name: string } | null>(null)
  let editing = $state<{ path: string; name: string } | null>(null)
  let moving = $state<FileEntry | null>(null)
  let editor = $state<TextEditorCapabilities>({ extensions: [], maximumBytes: 0 })
  const writable = $derived(listing !== null && canWrite(listing.access))
  const singleFile = $derived(listing?.singleFile === true)
  // The one file of such a share can be replaced, and nothing can come beside it.
  const extensible = $derived(writable && !singleFile)
  // The files of a protected folder stay as they are, for the owner too. New ones are welcome (ADR 0076).
  const kept = $derived(listing?.protected === true)
  let protection = $state<ProtectedFolderList>({ folders: [], unlockSeconds: 0 })
  const isHome = $derived(listing?.access === 'owner' && share === undefined)
  const protectedBy = $derived(isHome ? protectionOf(protection.folders, listing?.path ?? path) : undefined)
  let capabilities = $state<PreviewCapabilities>({ thumbnailExtensions: [], previewExtensions: [], mediaTypes: {} })
  let view = $state<FilesView>(readView(localStorage.getItem(viewStorageKey)))
  let viewing = $state<number | null>(null)
  let reading = $state<{ path: string; name: string } | null>(null)
  const readsInTidhold = opensInTidhold(currentDocumentEnvironment())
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

  // By name: looked for in the whole list for each row, a folder of thousands of files would freeze the page.
  const trackPlaces = $derived(new Map(tracks.map((track, index) => [track.name, index])))
  const mediaPlaces = $derived(new Map(media.map((item, index) => [item.name, index])))

  function trackOf(entry: FileEntry): number {
    return entry.isFolder ? -1 : (trackPlaces.get(entry.name) ?? -1)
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

    const index = entry.isFolder ? -1 : (mediaPlaces.get(entry.name) ?? -1)
    return index < 0 ? undefined : () => (viewing = index)
  }
  const loading = new Task()
  const acting = new Task()
  const questions = new PendingQuestion()
  const deleting = $derived(fileDeletions.names)

  // Two readings may cross, after two deletions or when the user moves on: only the last one asked is shown.
  let readings = 0

  async function load() {
    const reading = ++readings
    await loading.run(async () => {
      try {
        const [read, folders] = await Promise.all([
          api.get<FolderListing>(listUrl(path, share)),
          share === undefined ? api.get<ProtectedFolderList>('/api/protected-folders') : undefined,
        ])
        if (reading === readings) {
          protection = folders ?? { folders: [], unlockSeconds: 0 }
          listing = read
        }
      } catch (error) {
        // The failure of a folder the user has left says nothing about the one on screen.
        if (reading === readings) {
          throw error
        }
      }
    })
  }

  $effect(() => {
    fileDeletions.onEnd = load
    return () => {
      fileDeletions.onEnd = null
      fileDeletions.forgetErrors()
    }
  })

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
    // They name a file of the folder just left: answered here, they would act on the file of the same name.
    moving = null
    questions.cancel()
    viewing = null
    reading = null
    void load()
  })

  // The pickers of the New menu, and its form for a folder's name.
  let filesPicker = $state<HTMLInputElement>()
  let replacementPicker = $state<HTMLInputElement | null>(null)
  let photosPicker = $state<HTMLInputElement>()
  let folderPicker = $state<HTMLInputElement>()
  let folderField = $state<HTMLInputElement>()
  let fileField = $state<HTMLInputElement>()
  let fileName = $state('')
  // The New menu names a folder or a text file in a form above the list, one at a time.
  let naming = $state<'folder' | 'text' | null>(null)
  // A computer's file browser already shows photos. The item is for touch screens, where it opens the gallery.
  const touchScreen = window.matchMedia('(pointer: coarse)').matches

  async function startFolder() {
    naming = 'folder'
    await tick()
    folderField?.focus()
  }

  async function startTextFile() {
    naming = 'text'
    acting.error = ''
    await tick()
    fileField?.focus()
  }

  function stopNaming(event: KeyboardEvent) {
    if (event.key === 'Escape') {
      naming = null
    }
  }

  // An empty file, created only if no file has the name yet, then opened in the editor for the user to write in.
  async function createTextFile() {
    const chosen = newTextFileName(fileName, listing?.entries.map((entry) => entry.name) ?? [], editor)
    if (chosen.kind !== 'ok') {
      acting.error =
        chosen.kind === 'exists'
          ? t('files.text-file-exists', { name: chosen.name })
          : chosen.kind === 'empty'
            ? t('files.text-file-empty')
            : t('files.text-file-not-text', { extensions: editor.extensions.join(', ') })
      return
    }

    const target = joinPath(path, chosen.name)
    const created = await acting.run(async () => {
      try {
        await api.create(target, new Blob([]), share)
      } catch (error) {
        // The condition sent with the file refuses a name taken since the folder was read, by another device or person.
        if (error instanceof ApiError && error.status === 412) {
          throw new Error(t('files.text-file-exists', { name: chosen.name }), { cause: error })
        }

        throw error
      }
    })
    if (created) {
      fileName = ''
      naming = null
      await load()
      edit(target, chosen.name)
    }
  }

  // The editor holds one file: opening another one closes the first.
  function edit(target: string, name: string) {
    if (editing?.path !== target) {
      unsavedText.leave(() => (editing = { path: target, name }))
    }
  }

  async function createFolder() {
    if (await acting.run(() => api.post(`/api/files/folders${spaceQuery(share, '?')}`, { path: joinPath(path, folderName.trim()) }))) {
      folderName = ''
      naming = null
      await load()
    }
  }

  function change(entry: FileEntry) {
    return (request: { kind: 'move'; to: string } | { kind: 'delete' }) => {
      const from = joinPath(path, entry.name)
      if (request.kind === 'move') {
        return acting.run(async () => {
          await api.post(`/api/files/move${spaceQuery(share, '?')}`, { from, to: request.to })
          await load()
        })
      }

      const address = `${apiPath('files')}?path=${encodeURIComponent(from)}${spaceQuery(share, '&')}`
      return fileDeletions.run(deletionKey(entry), entry.name, () => api.delete(address))
    }
  }

  // The server locks an unlocked folder by itself: the page says so when it happens, wherever the user went meanwhile.
  $effect(() => {
    const wait = untilNextLock(protection.folders, Date.now(), protection.unlockSeconds)
    if (wait === null) {
      return
    }

    const timer = setTimeout(() => void load(), wait)
    return () => clearTimeout(timer)
  })

  function protect(entry: FileEntry) {
    questions.ask({
      title: t('protection.confirm', { name: entry.name }),
      message: t('protection.confirm-detail'),
      confirmLabel: t('entry.protect'),
      danger: false,
      run: () =>
        acting.run(async () => {
          await api.post('/api/protected-folders', { path: joinPath(path, entry.name) })
          await load()
        }),
    })
  }

  // The protected folder a row stands for, if any.
  function protectionOfRow(entry: FileEntry) {
    return isHome && entry.isFolder && protectedBy === undefined ? protectionOf(protection.folders, joinPath(listing?.path ?? path, entry.name)) : undefined
  }

  // The same path in a share and in the user's own files names two entries.
  function deletionKey(entry: FileEntry): string {
    return `${share ?? ''}:${joinPath(path, entry.name)}`
  }

  // The entry is read before the picker closes: once closed, nothing names the entry being moved any more.
  async function moveTo(target: string) {
    const entry = moving
    if (entry === null) {
      return
    }

    moving = null
    await change(entry)({ kind: 'move', to: joinPath(target, entry.name) })
  }

  function chooseFiles(event: Event) {
    const input = event.currentTarget as HTMLInputElement
    if (input.files !== null && input.files.length > 0) {
      void uploads.add(treeFromInput(input.files), path, share)
    }

    input.value = ''
  }

  // Sent under the name of the shared file, whatever the chosen one is called: the queue then asks before it replaces.
  function chooseReplacement(event: Event) {
    const input = event.currentTarget as HTMLInputElement
    const file = input.files?.item(0)
    const name = listing?.entries[0]?.name
    if (file != null && name !== undefined) {
      void uploads.add({ files: [{ file, path: name }], folders: [] }, path, share)
    }

    input.value = ''
  }

  let dropping = $state(false)

  function dragOver(event: DragEvent) {
    if (!extensible || !(event.dataTransfer?.types.includes('Files') ?? false)) {
      return
    }

    event.preventDefault()
    dropping = true
  }

  async function drop(event: DragEvent) {
    dropping = false
    if (!extensible || event.dataTransfer === null) {
      return
    }

    event.preventDefault()
    // The entries must be taken during the event: the browser empties the transfer once the handler returns.
    const entries = [...event.dataTransfer.items].map((item) => item.webkitGetAsEntry()).filter((entry) => entry !== null)
    const files = [...event.dataTransfer.files]
    // Reading a large folder takes a while. What was dropped here goes here, wherever the user is by then.
    const target = path
    const space = share
    await acting.run(async () => {
      const tree = entries.length > 0 ? await treeFromEntries(entries as DroppedEntry[]) : treeFromInput(files)
      void uploads.add(tree, target, space)
    })
  }
</script>

<!-- The whole screen takes dropped files and folders. The outline shows where they will go. -->
<div class="drop-area" role="region" aria-label={t('files.drop-label')} data-dropping={dropping} ondragover={dragOver} ondragleave={() => (dropping = false)} ondrop={drop}>
<div class="heading">
  <div>
    <h2>{share === undefined ? t('files.title') : singleFile ? t('files.shared-file-title') : t('files.shared-title')}</h2>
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
    {#if writable && singleFile && !kept}
      <button type="button" class="secondary" onclick={() => replacementPicker?.click()}><Icon name="upload" size={16} />{t('files.replace-file')}</button>
      <input bind:this={replacementPicker} class="visually-hidden" type="file" tabindex="-1" aria-label={t('files.replacement')} onchange={chooseReplacement} />
    {/if}
    {#if extensible}
      <PopupMenu buttonClass="new">
        {#snippet trigger()}
          <Icon name="plus" size={16} />{t('files.new')}<Icon name="chevron-down" size={14} />
        {/snippet}
        {#snippet items()}
          <button type="button" role="menuitem" tabindex="-1" onclick={startFolder}><Icon name="folder-plus" />{t('files.new-folder')}</button>
          {#if editor.extensions.length > 0 && !kept}
            <button type="button" role="menuitem" tabindex="-1" onclick={startTextFile}><Icon name="text" />{t('files.new-text-file')}</button>
          {/if}
          <div role="separator"></div>
          <button type="button" role="menuitem" tabindex="-1" onclick={() => filesPicker?.click()}><Icon name="upload" />{t('files.upload-files')}</button>
          <!-- On a phone, this picker opens the gallery or the camera instead of the file browser. -->
          {#if touchScreen}
            <button type="button" role="menuitem" tabindex="-1" onclick={() => photosPicker?.click()}><Icon name="photos" />{t('files.upload-photos')}</button>
          {/if}
          <button type="button" role="menuitem" tabindex="-1" onclick={() => folderPicker?.click()}><Icon name="folder-up" />{t('files.upload-folder')}</button>
        {/snippet}
      </PopupMenu>
      <!-- The pickers the menu opens. Out of sight and out of the tab order, the menu items are their visible controls. -->
      <span class="pickers">
        <input bind:this={filesPicker} class="visually-hidden" type="file" multiple tabindex="-1" aria-label={t('files.upload-files')} onchange={chooseFiles} />
        <input bind:this={photosPicker} class="visually-hidden" type="file" multiple accept="image/*,video/*" tabindex="-1" aria-label={t('files.upload-photos')} onchange={chooseFiles} />
        <input bind:this={folderPicker} class="visually-hidden" type="file" webkitdirectory tabindex="-1" aria-label={t('files.upload-folder')} onchange={chooseFiles} />
      </span>
    {/if}
    {#if listing !== null && !singleFile}
      <a class="button secondary" href={archiveUrl(path, share)} download>
        <FolderDown size={16} strokeWidth={1.75} aria-hidden="true" />{t('files.download-folder')}
      </a>
    {/if}
  </div>
</div>

{#if extensible && naming === 'folder'}
  <form class="inline new-folder" onsubmit={onSubmit(createFolder)}>
    <label>
      <span class="visually-hidden">{t('files.folder-name')}</span>
      <input bind:this={folderField} bind:value={folderName} required placeholder={t('files.folder-name')} onkeydown={stopNaming} />
    </label>
    <button type="submit" disabled={acting.busy}><Icon name="folder-plus" size={16} tone="inherit" />{t('files.create-folder')}</button>
    <button type="button" class="secondary" onclick={() => (naming = null)}>{t('entry.cancel')}</button>
  </form>
{:else if extensible && naming === 'text'}
  <form class="inline new-folder" onsubmit={onSubmit(createTextFile)}>
    <label>
      <span class="visually-hidden">{t('files.text-file-name')}</span>
      <input bind:this={fileField} bind:value={fileName} required placeholder={t('files.text-file-name')} aria-describedby="{id}-text-hint" onkeydown={stopNaming} />
    </label>
    <button type="submit" disabled={acting.busy}><Icon name="text" size={16} tone="inherit" />{t('files.create-text-file')}</button>
    <button type="button" class="secondary" onclick={() => (naming = null)}>{t('entry.cancel')}</button>
    <p id="{id}-text-hint" class="muted hint">{t('files.text-file-hint', { extension: editor.extensions[0] })}</p>
  </form>
{/if}

{#if listing !== null && !writable}
  <p class="muted">{singleFile ? t('files.read-only-file') : t('files.read-only')}</p>
{/if}

{#if protectedBy !== undefined}
  <ProtectionBanner {api} folder={protectedBy} minutes={Math.max(1, Math.floor(protection.unlockSeconds / 60))} onChanged={load} />
{:else if kept && share !== undefined && extensible}
  <p class="muted">{t('protection.shared-hint')}</p>
{/if}

{#if sharing !== null}
  {@const target = { path: sharing }}
  {@const name = sharing.slice(sharing.lastIndexOf('/') + 1)}
  {#key sharing}
    <LazyView part={sharePanel}>{#snippet children(SharePanel)}<SharePanel {api} {target} {name} isOwner={true} onClose={() => (sharing = null)} />{/snippet}</LazyView>
  {/key}
{/if}

{#if linking !== null}
  <!-- A new panel for each entry: a link shown once for one file must not stay on screen for the next. -->
  {@const link = linking}
  {#key link.path}
    <LazyView part={linkPanel}>{#snippet children(LinkPanel)}<LinkPanel {api} path={link.path} name={link.name} isFolder={link.isFolder} onClose={() => (linking = null)} />{/snippet}</LazyView>
  {/key}
{/if}

{#if editing !== null}
  {@const edited = editing}
  {#key edited.path}
    <LazyView part={textEditor}>{#snippet children(TextEditor)}<TextEditor {api} path={edited.path} name={edited.name} {share} canWrite={writable && !kept} onSaved={load} onClose={() => (editing = null)} />{/snippet}</LazyView>
  {/key}
{/if}

{#if versioning !== null}
  {@const versioned = versioning}
  {#key versioned.path}
    <LazyView part={versionsPanel}>{#snippet children(VersionsPanel)}<VersionsPanel {api} path={versioned.path} name={versioned.name} {share} canWrite={writable && !kept} onRestored={load} onClose={() => (versioning = null)} />{/snippet}</LazyView>
  {/key}
{/if}

<DeletionStatus deletions={fileDeletions} message={deleting.length === 0 ? '' : t('entry.deleting-names', { names: deleting.join(', ') })} />
<ErrorText message={acting.error} />
<ErrorText message={loading.error} />

{#if listing !== null}
  {#if listing.entries.length === 0}
    <div class="empty">
      <Icon name="folder" size={40} />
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
                <span class="picture"><KindIcon kind="folder" size={56} /></span>
                <span class="caption">{entry.name}{#if protectionOfRow(entry) !== undefined}<span class="guarded" title={t('entry.protected')}><ShieldCheck size={16} strokeWidth={1.75} aria-hidden="true" /><span class="visually-hidden">{t('entry.protected')}</span></span>{/if}</span>
              </a>
            {:else}
              <a class="tile" href={contentUrl(entryPath, share)} download={open === undefined ? entry.name : undefined} onclick={(event) => { if (open !== undefined) { event.preventDefault(); open() } }}>
                <span class="picture">
                  {#if hasExtension(entry.name, capabilities.thumbnailExtensions)}
                    <Thumbnail path={entryPath} {share}>
                      {#snippet fallback()}<KindIcon kind={kindOf(entry.name, false)} size={56} />{/snippet}
                    </Thumbnail>
                  {:else}
                    <KindIcon kind={kindOf(entry.name, false)} size={56} />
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
          {@const guard = protectionOfRow(entry)}
          <EntryRow
            folder={path}
            {entry}
            {share}
            canWrite={extensible}
            kept={kept || (guard !== undefined && !isUnlocked(guard)) || (isHome && entry.isFolder && holdsLocked(protection.folders, joinPath(listing.path, entry.name)))}
            guarded={guard !== undefined}
            onProtect={isHome && entry.isFolder && guard === undefined && protectedBy === undefined ? () => protect(entry) : undefined}
            deleting={fileDeletions.has(deletionKey(entry))}
            onChange={change(entry)}
            onMove={() => (moving = entry)}
            onAsk={(question) => questions.ask(question)}
            hasThumbnail={!entry.isFolder && hasExtension(entry.name, capabilities.thumbnailExtensions)}
            hasPreview={!entry.isFolder && hasExtension(entry.name, capabilities.previewExtensions)}
            onOpen={opener(entry)}
            onPreview={readsInTidhold ? () => (reading = { path: joinPath(path, entry.name), name: entry.name }) : undefined}
            onPlayFolder={trackOf(entry) >= 0 ? () => player.playFolder(tracks, trackOf(entry)) : undefined}
            onEnqueue={trackOf(entry) >= 0 ? () => player.enqueue(tracks[trackOf(entry)]) : undefined}
            onShare={listing.access === 'owner' && share === undefined ? () => (sharing = joinPath(path, entry.name)) : undefined}
            onVersions={() => (versioning = { path: joinPath(path, entry.name), name: entry.name })}
            onEdit={!entry.isFolder && canEditText(entry.name, entry.size, editor) ? () => edit(joinPath(path, entry.name), entry.name) : undefined}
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

<QuestionDialog pending={questions} />

{#if moving !== null}
  {@const entry = moving}
  <FolderPicker
    {api}
    item={{ path: joinPath(path, entry.name), isFolder: entry.isFolder }}
    title={t('picker.title', { name: entry.name })}
    confirmLabel={t('picker.move-here')}
    rootName={share === undefined ? t('files.home') : t('files.top')}
    {share}
    onPick={moveTo}
    onCancel={() => (moving = null)}
  />
{/if}

{#if viewing !== null && media.length > 0}
  {@const start = Math.min(viewing, media.length - 1)}
  <LazyView part={mediaViewer}>{#snippet children(MediaViewer)}<MediaViewer items={media} {start} {share} onClose={() => (viewing = null)} />{/snippet}</LazyView>
{/if}

{#if reading !== null}
  {@const file = reading}
  <LazyView part={documentViewer}>{#snippet children(DocumentViewer)}<DocumentViewer path={file.path} name={file.name} {share} onClose={() => (reading = null)} />{/snippet}</LazyView>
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

  .picture :global(img) {
    width: 100%;
    height: 100%;
    object-fit: cover;
  }

  .tile:hover .picture,
  .tile:focus-visible .picture {
    border-color: var(--accent);
  }

  .guarded {
    margin-left: 4px;
    color: var(--accent);
    vertical-align: -3px;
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

  .pickers {
    position: relative;
    width: 0;
    height: 0;
    overflow: hidden;
  }

  .new-folder {
    margin: -8px 0 20px;
  }

  .new-folder input {
    width: 240px;
  }

  .new-folder .hint {
    flex-basis: 100%;
    margin: 0;
    font-size: 13px;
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
    .new-folder {
      flex-wrap: nowrap;
    }

    /* A field's own minimum width would otherwise push the buttons past the edge of a phone. */
    .new-folder label {
      flex: 1;
      min-width: 0;
    }

    .new-folder input {
      width: 100%;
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
