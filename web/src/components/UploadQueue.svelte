<script lang="ts">
  import { ApiError, describeError, type ApiClient } from '../lib/api'
  import { formatSize, joinPath } from '../lib/files'

  let { api, folder, share, onUploaded }: { api: ApiClient; folder: string; share?: string; onUploaded: () => Promise<void> } = $props()

  type State = 'waiting' | 'sending' | 'done' | 'taken' | 'failed'

  interface Upload {
    id: number
    file: File
    path: string
    loaded: number
    state: State
    message: string
    controller: AbortController
  }

  let uploads = $state<Upload[]>([])
  let running = false
  let nextId = 0

  /** Adds files to the queue; they go one after another, which keeps the server's per-user limit out of the way. */
  export function add(files: FileList | File[]) {
    for (const file of files) {
      uploads.push({ id: nextId++, file, path: joinPath(folder, file.name), loaded: 0, state: 'waiting', message: '', controller: new AbortController() })
    }

    void drain()
  }

  async function drain() {
    if (running) {
      return
    }

    running = true
    try {
      let upload = uploads.find((entry) => entry.state === 'waiting')
      while (upload !== undefined) {
        await send(upload, false)
        upload = uploads.find((entry) => entry.state === 'waiting')
      }
    } finally {
      running = false
    }
  }

  async function send(upload: Upload, overwrite: boolean) {
    upload.state = 'sending'
    upload.loaded = 0
    try {
      await api.upload(upload.path, upload.file, {
        overwrite,
        share,
        signal: upload.controller.signal,
        onProgress: (loaded) => (upload.loaded = loaded),
      })
      upload.state = 'done'
      upload.loaded = upload.file.size
      await onUploaded()
    } catch (error) {
      upload.state = error instanceof ApiError && error.status === 409 ? 'taken' : 'failed'
      upload.message = describeError(error)
    }
  }

  async function replace(upload: Upload) {
    upload.controller = new AbortController()
    await send(upload, true)
  }

  function cancel(upload: Upload) {
    if (upload.state === 'waiting') {
      uploads.splice(uploads.indexOf(upload), 1)
      return
    }

    upload.controller.abort()
  }

  function clearFinished() {
    uploads = uploads.filter((upload) => upload.state === 'waiting' || upload.state === 'sending')
  }

  const labels: Record<State, string> = {
    waiting: 'Waiting',
    sending: 'Sending',
    done: 'Sent',
    taken: 'Name taken',
    failed: 'Failed',
  }
</script>

{#if uploads.length > 0}
  <section class="card" aria-label="Uploads">
    <h3>Uploads</h3>
    <ul class="uploads">
      {#each uploads as upload (upload.id)}
        <li data-state={upload.state}>
          <span class="name">{upload.path}</span>
          <progress max={Math.max(upload.file.size, 1)} value={upload.loaded} aria-label={`Progress of ${upload.file.name}`}></progress>
          <span class="figure">{formatSize(upload.loaded)} / {formatSize(upload.file.size)} · {labels[upload.state]}</span>
          {#if upload.message}
            <span class="error">{upload.message}</span>
          {/if}
          {#if upload.state === 'taken'}
            <button type="button" class="secondary" onclick={() => replace(upload)} aria-label={`Replace ${upload.file.name}`}>Replace</button>
          {/if}
          {#if upload.state === 'waiting' || upload.state === 'sending'}
            <button type="button" class="secondary" onclick={() => cancel(upload)} aria-label={`Cancel ${upload.file.name}`}>Cancel</button>
          {/if}
        </li>
      {/each}
    </ul>
    <button type="button" class="secondary" onclick={clearFinished}>Clear finished uploads</button>
  </section>
{/if}

<style>
  .uploads {
    list-style: none;
    margin: 0 0 16px;
    padding: 0;
    display: grid;
    gap: 12px;
  }

  .uploads li {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 4px 12px;
    padding-bottom: 12px;
    border-bottom: 1px solid var(--border);
  }

  .name {
    flex: 1 1 100%;
    min-width: 0;
    font-weight: 500;
    overflow-wrap: anywhere;
  }

  progress {
    flex: 1 1 128px;
    height: 6px;
    accent-color: var(--accent);
  }

  li[data-state='failed'] .figure,
  li[data-state='taken'] .figure {
    color: var(--danger);
  }
</style>
