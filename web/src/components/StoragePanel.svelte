<script lang="ts">
  import { onDestroy, onMount } from 'svelte'
  import { apiPath, type ApiClient } from '../lib/api'
  import type { HomeMoveList, HomeMoveSummary, StorageLocationSummary, UserSummary } from '../lib/contracts'
  import { formatDateTime, onSubmit } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { canCancel, isRunning, moveStatus } from '../lib/moves'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'
  import { PendingQuestion, type Question } from '../lib/questions.svelte'
  import QuestionDialog from './QuestionDialog.svelte'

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
  // Loads overlap (the first one, an action's reload, the progress refresh). Only the latest one may show its result,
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

  // Read again while a move runs, as often as the server saves its progress. Stops once every move has ended.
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

  const questions = new PendingQuestion()

  function move() {
    const user = users.find((entry) => entry.id === movedUser)
    const location = locations.find((entry) => entry.id === target)
    if (!user || !location) {
      return
    }

    questions.ask({
      title: t('storage.move-confirm', { user: user.userName, location: location.name }),
      message: t('storage.move-detail'),
      confirmLabel: t('storage.move-files'),
      danger: false,
      run: () =>
        moving.run(async () => {
          await api.post(apiPath('admin', 'users', user.id, 'home', 'move'), { locationId: location.id })
          await load()
        }),
    })
  }

  function act(question: Omit<Question, 'run'>, work: () => Promise<unknown>) {
    questions.ask({
      ...question,
      run: () =>
        acting.run(async () => {
          await work()
          await load()
        }),
    })
  }

  onMount(() => {
    void acting.run(load)
  })

  // An answer on its way when the screen closes must not start the refresh again.
  onDestroy(() => {
    latestLoad++
    clearTimeout(refresh)
  })
</script>

<section class="card">
  <h3>{t('storage.add-title')}</h3>
  <p class="muted">{t('storage.add-intro')}</p>
  <form class="inline" onsubmit={onSubmit(add)}>
    <label>{t('storage.location-name')} <input bind:value={name} required autocomplete="off" /></label>
    <label>{t('storage.folder-on-server')} <input bind:value={rootPath} required placeholder="/mnt/disk2/tidhold" autocomplete="off" /></label>
    <button disabled={adding.busy}>{t('storage.add')}</button>
  </form>
  <ErrorText message={adding.error} />
</section>

<section class="card">
  <h3>{t('storage.locations-title')}</h3>
  <ErrorText message={acting.error} />
  <table>
    <thead><tr><th>{t('storage.column.location')}</th><th>{t('storage.column.folder')}</th><th>{t('storage.column.homes')}</th><th>{t('storage.column.actions')}</th></tr></thead>
    <tbody>
      {#each locations as location (location.id)}
        <tr>
          <td>
            <strong>{location.name}</strong>
            {#if location.isDefault}<br /><span class="muted">{t('storage.default-for-new')}</span>{/if}
            {#if !location.available}<br /><span class="error">{t('storage.unreachable')}</span>{/if}
          </td>
          <td><code>{location.rootPath}</code></td>
          <td>{location.homeCount}</td>
          <td><div class="actions">
            {#if !location.isDefault}
              <button type="button" class="secondary" disabled={acting.busy || !location.available}
                onclick={() => act({ title: t('storage.make-default-confirm', { name: location.name }), message: t('storage.make-default-detail'), confirmLabel: t('storage.make-default'), danger: false }, () => api.post(apiPath('admin', 'storage-locations', location.id, 'default')))}>
                {t('storage.make-default')}
              </button>
              {#if location.homeCount === 0}
                <button type="button" class="danger" disabled={acting.busy}
                  onclick={() => act({ title: t('storage.remove-confirm', { name: location.name }), message: t('storage.remove-detail'), confirmLabel: t('storage.remove'), danger: true }, () => api.delete(apiPath('admin', 'storage-locations', location.id)))}>
                  {t('storage.remove')}
                </button>
              {/if}
            {/if}
          </div></td>
        </tr>
      {/each}
    </tbody>
  </table>
</section>

<section class="card">
  <h3>{t('storage.move-title')}</h3>
  <p class="muted">{t('storage.move-intro')}</p>
  <form class="inline" onsubmit={onSubmit(move)}>
    <label>
      {t('storage.user')}
      <select bind:value={movedUser} required>
        <option value="" disabled>{t('storage.choose-user')}</option>
        {#each users as user (user.id)}
          <option value={user.id}>{user.displayName} ({user.userName})</option>
        {/each}
      </select>
    </label>
    <label>
      {t('storage.move-to')}
      <select bind:value={target} required>
        <option value="" disabled>{t('storage.choose-location')}</option>
        {#each locations.filter((location) => location.available) as location (location.id)}
          <option value={location.id}>{location.name}</option>
        {/each}
      </select>
    </label>
    <button disabled={moving.busy}>{t('storage.move-files')}</button>
  </form>
  <ErrorText message={moving.error} />
</section>

<section class="card">
  <h3>{t('storage.moves-title')}</h3>
  {#if moves.length === 0}
    <p class="muted">{t('storage.no-moves')}</p>
  {:else}
    <table>
      <thead><tr><th>{t('storage.column.user')}</th><th>{t('storage.column.from')}</th><th>{t('storage.column.to')}</th><th>{t('storage.column.status')}</th><th>{t('storage.column.asked')}</th><th>{t('storage.column.actions')}</th></tr></thead>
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
            <td><div class="actions">
              {#if canCancel(entry)}
                <button type="button" class="secondary" disabled={acting.busy}
                  onclick={() => act({ title: t('storage.cancel-confirm', { name: entry.userName ?? '' }), message: t('storage.cancel-detail'), confirmLabel: t('storage.cancel-move'), danger: true }, () => api.post(apiPath('admin', 'home-moves', entry.id, 'cancel')))}>
                  {t('storage.cancel')}
                </button>
              {/if}
              {#if entry.oldCopyKept}
                <button type="button" class="danger" disabled={acting.busy}
                  onclick={() => act({ title: t('storage.delete-old-confirm', { name: entry.userName ?? '', location: entry.sourceLocation }), message: t('confirm.irreversible'), confirmLabel: t('storage.delete-old'), danger: true }, () => api.delete(apiPath('admin', 'home-moves', entry.id, 'old-copy')))}>
                  {t('storage.delete-old')}
                </button>
              {/if}
            </div></td>
          </tr>
        {/each}
      </tbody>
    </table>
  {/if}
</section>

<QuestionDialog pending={questions} />
