<script lang="ts">
  import { onDestroy, onMount } from 'svelte'
  import { apiPath, type ApiClient } from '../lib/api'
  import type { HomeMoveList, HomeMoveSummary, StorageLocationSummary, UserSummary } from '../lib/contracts'
  import { formatDateTime, onSubmit } from '../lib/forms'
  import { canCancel, isRunning, moveStatus } from '../lib/moves'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'

  let { api }: { api: ApiClient } = $props()

  let locations = $state<StorageLocationSummary[]>([])
  let users = $state<UserSummary[]>([])
  let moves = $state<HomeMoveSummary[]>([])
  let name = $state('')
  let rootPath = $state('')
  let movedUser = $state('')
  let target = $state('')
  const adding = new Task()
  const moving = new Task()
  const acting = new Task()
  let refresh: ReturnType<typeof setTimeout> | undefined
  // Loads overlap (the first one, an action's reload, the progress refresh); only the latest one may show its result,
  // or a slow early answer would bring back a list from before the action.
  let latestLoad = 0

  async function load() {
    const current = ++latestLoad
    const [locationList, userList] = await Promise.all([
      api.get<StorageLocationSummary[]>('/api/admin/storage-locations'),
      api.get<UserSummary[]>('/api/admin/users'),
    ])
    if (current !== latestLoad) {
      return
    }

    locations = locationList
    users = userList
    await loadMoves()
  }

  // Read again while a move runs, as often as the server saves its progress; stops once every move has ended.
  async function loadMoves() {
    clearTimeout(refresh)
    const current = ++latestLoad
    const list = await api.get<HomeMoveList>('/api/admin/home-moves')
    if (current !== latestLoad) {
      return
    }

    moves = list.moves
    if (moves.some(isRunning)) {
      refresh = setTimeout(() => void acting.run(reloadAfterMove), list.refreshMilliseconds)
    }
  }

  async function reloadAfterMove() {
    const running = moves.some(isRunning)
    await loadMoves()
    if (running && !moves.some(isRunning)) {
      await load()
    }
  }

  async function add() {
    const added = await adding.run(async () => {
      await api.post('/api/admin/storage-locations', { name, rootPath })
      await load()
    })
    if (added) {
      name = rootPath = ''
    }
  }

  async function move() {
    const user = users.find((entry) => entry.id === movedUser)
    const location = locations.find((entry) => entry.id === target)
    if (!user || !location || !confirm(`Move the files of ${user.userName} to ${location.name}? They stay read-only until the move ends.`)) {
      return
    }

    await moving.run(async () => {
      await api.post(apiPath('admin', 'users', user.id, 'home', 'move'), { locationId: location.id })
      await load()
    })
  }

  async function act(question: string, work: () => Promise<void>) {
    if (confirm(question)) {
      await acting.run(async () => {
        await work()
        await load()
      })
    }
  }

  onMount(() => {
    void acting.run(load)
  })

  onDestroy(() => clearTimeout(refresh))
</script>

<section class="card">
  <h3>Add a storage location</h3>
  <p class="muted">A folder the server can write to, for example a disk mounted in the container. It must not be inside another location.</p>
  <form class="inline" onsubmit={onSubmit(add)}>
    <label>Location name <input bind:value={name} required autocomplete="off" /></label>
    <label>Folder on the server <input bind:value={rootPath} required placeholder="/mnt/disk2/tidhold" autocomplete="off" /></label>
    <button disabled={adding.busy}>Add the location</button>
  </form>
  <ErrorText message={adding.error} />
</section>

<section class="card">
  <h3>Storage locations</h3>
  <ErrorText message={acting.error} />
  <table>
    <thead><tr><th>Location</th><th>Folder</th><th>Homes</th><th>Actions</th></tr></thead>
    <tbody>
      {#each locations as location (location.id)}
        <tr>
          <td>
            <strong>{location.name}</strong>
            {#if location.isDefault}<br /><span class="muted">Default for new users</span>{/if}
            {#if !location.available}<br /><span class="error">Cannot be reached</span>{/if}
          </td>
          <td><code>{location.rootPath}</code></td>
          <td>{location.homeCount}</td>
          <td class="actions">
            {#if !location.isDefault}
              <button type="button" class="secondary" disabled={acting.busy || !location.available}
                onclick={() => act(`Create the homes of new users in ${location.name}?`, () => api.post(apiPath('admin', 'storage-locations', location.id, 'default')))}>
                Make default
              </button>
              {#if location.homeCount === 0}
                <button type="button" class="danger" disabled={acting.busy}
                  onclick={() => act(`Remove ${location.name}? Its folder stays on the disk.`, () => api.delete(apiPath('admin', 'storage-locations', location.id)))}>
                  Remove
                </button>
              {/if}
            {/if}
          </td>
        </tr>
      {/each}
    </tbody>
  </table>
</section>

<section class="card">
  <h3>Move a user's files</h3>
  <p class="muted">The files are copied and checked, then the user's home switches to the new location. The old folder is kept until you remove it.</p>
  <form class="inline" onsubmit={onSubmit(move)}>
    <label>
      User
      <select bind:value={movedUser} required>
        <option value="" disabled>Choose a user</option>
        {#each users as user (user.id)}
          <option value={user.id}>{user.displayName} ({user.userName})</option>
        {/each}
      </select>
    </label>
    <label>
      Move to
      <select bind:value={target} required>
        <option value="" disabled>Choose a location</option>
        {#each locations.filter((location) => location.available) as location (location.id)}
          <option value={location.id}>{location.name}</option>
        {/each}
      </select>
    </label>
    <button disabled={moving.busy}>Move the files</button>
  </form>
  <ErrorText message={moving.error} />
</section>

<section class="card">
  <h3>Moves</h3>
  {#if moves.length === 0}
    <p class="muted">No move was asked for.</p>
  {:else}
    <table>
      <thead><tr><th>User</th><th>From</th><th>To</th><th>Status</th><th>Asked</th><th>Actions</th></tr></thead>
      <tbody>
        {#each moves as entry (entry.id)}
          <tr>
            <td>{entry.userName}</td>
            <td>{entry.sourceLocation}</td>
            <td>{entry.targetLocation}</td>
            <td>
              {moveStatus(entry)}
              {#if entry.error}<br /><span class="error">{entry.error}</span>{/if}
            </td>
            <td>{formatDateTime(entry.requestedAt)}</td>
            <td class="actions">
              {#if canCancel(entry)}
                <button type="button" class="secondary" disabled={acting.busy}
                  onclick={() => act(`Cancel the move of ${entry.userName}? The copy made so far is removed.`, () => api.post(apiPath('admin', 'home-moves', entry.id, 'cancel')))}>
                  Cancel
                </button>
              {/if}
              {#if entry.oldCopyKept}
                <button type="button" class="danger" disabled={acting.busy}
                  onclick={() => act(`Delete the old copy of the files of ${entry.userName} in ${entry.sourceLocation}? This cannot be undone.`, () => api.delete(apiPath('admin', 'home-moves', entry.id, 'old-copy')))}>
                  Delete old copy
                </button>
              {/if}
            </td>
          </tr>
        {/each}
      </tbody>
    </table>
  {/if}
</section>
