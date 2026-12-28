<script lang="ts">
  import { onMount } from 'svelte'
  import { describeError, type ApiClient } from '../lib/api'
  import type { ChatDirectory, DirectoryResult, GrantSummary, SharePeople } from '../lib/contracts'
  import { onSubmit } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'
  import PeoplePicker from './PeoplePicker.svelte'

  type Right = GrantSummary['right']
  type Grantee = Pick<GrantSummary, 'kind' | 'id'>

  let {
    api,
    grants,
    ownerId,
    rights,
    onGive,
    onGiven,
  }: {
    api: ApiClient
    grants: GrantSummary[]
    /** Who owns what is shared. They hold every right already, so they are not offered. */
    ownerId?: string
    rights: { value: Right; label: string }[]
    /** Gives the right to one person or group. It throws when the server refuses. */
    onGive: (grantee: Grantee, right: Right) => Promise<void>
    /** Reads who has access again, once everyone chosen was asked for. */
    onGiven: () => Promise<void>
  } = $props()

  let listed = $state<SharePeople | null>(null)
  let found = $state<DirectoryResult>({ users: [], groups: [] })
  let query = $state('')
  let searchNotice = $state('')
  let filter = $state('')
  let failures = $state<string[]>([])
  let users = $state<string[]>([])
  let groups = $state<string[]>([])
  let right = $state<Right>('read')
  const reading = new Task()
  const searching = new Task()
  const giving = new Task()

  /** The listed entries, then those a search added, without those that already have access. */
  function offered<T extends { id: string }>(kind: Grantee['kind'], first: T[], added: T[]): T[] {
    const given = new Set([ownerId, ...grants.filter((grant) => grant.kind === kind).map((grant) => grant.id)])
    const known = new Set(first.map((entry) => entry.id))
    return [...first, ...added.filter((entry) => !known.has(entry.id))].filter((entry) => !given.has(entry.id))
  }

  const directory = $derived<ChatDirectory>({
    people: offered('user', listed?.users ?? [], found.users).map((user) => ({ ...user, presence: null, isService: false })),
    groups: offered('group', listed?.groups ?? [], found.groups),
  })

  const names = $derived(new Map([...directory.people.map((person) => [person.id, person.displayName] as const), ...directory.groups.map((group) => [group.id, group.name] as const)]))

  async function read() {
    await reading.run(async () => {
      listed = await api.get<SharePeople>('/api/directory/people')
    })
  }

  onMount(() => {
    void read()
  })

  async function search() {
    searchNotice = ''
    await searching.run(async () => {
      const result = await api.get<DirectoryResult>(`/api/directory?query=${encodeURIComponent(query.trim())}`)
      if (result.users.length + result.groups.length === 0) {
        searchNotice = t('share-panel.no-match')
        return
      }

      found = { users: [...found.users, ...result.users], groups: [...found.groups, ...result.groups] }
      const added = [...result.users, ...result.groups].filter((entry) => names.has(entry.id))
      searchNotice = added.length === 0 ? t('share-panel.already-has-access') : t('share-panel.added', { names: added.map((entry) => names.get(entry.id) ?? '').join(', ') })
      // A name typed in the filter would hide the person who was just found.
      filter = ''
      query = ''
    })
  }

  /** Asks for each one in turn. A refusal does not stop the others, and only those refused stay ticked. */
  async function give() {
    failures = []
    const chosen: (Grantee & { name: string })[] = [
      ...users.map((id) => ({ kind: 'user' as const, id, name: names.get(id) ?? '' })),
      ...groups.map((id) => ({ kind: 'group' as const, id, name: names.get(id) ?? '' })),
    ]
    await giving.run(async () => {
      for (const { name, ...grantee } of chosen) {
        try {
          await onGive(grantee, right)
          users = users.filter((id) => id !== grantee.id)
          groups = groups.filter((id) => id !== grantee.id)
        } catch (error) {
          failures = [...failures, t('share-panel.refused', { name, reason: describeError(error) })]
        }
      }

      await onGiven()
    })
  }
</script>

<section class="grantees" aria-label={t('share-panel.give-access-to')}>
  <h4>{t('share-panel.give-access-to')}</h4>
  {#if listed === null}
    <ErrorText message={reading.error} />
    {#if reading.busy}
      <p class="muted" role="status">{t('share-panel.loading-people')}</p>
    {:else}
      <div><button type="button" class="secondary" onclick={read}>{t('share-panel.retry')}</button></div>
    {/if}
  {:else}
    <PeoplePicker {directory} bind:users bind:groups bind:text={filter} emptyText={t('share-panel.nobody-left')} />
    {#if !listed.isComplete}
      <form class="inline" onsubmit={onSubmit(search)}>
        <label>
          {t('share-panel.find')}
          <input bind:value={query} required />
        </label>
        <button type="submit" class="secondary" disabled={searching.busy}>{t('share-panel.search')}</button>
      </form>
      <ErrorText message={searching.error} />
      {#if searchNotice !== ''}<p class="muted" role="status">{searchNotice}</p>{/if}
    {/if}
    <form class="inline" onsubmit={onSubmit(give)}>
      <label>
        {t('share-panel.right-to-give')}
        <select bind:value={right}>
          {#each rights as option (option.value)}
            <option value={option.value}>{t(option.label)}</option>
          {/each}
        </select>
      </label>
      <button type="submit" disabled={giving.busy || users.length + groups.length === 0}>{t('share-panel.give-access')}</button>
    </form>
    {#each failures as failure (failure)}<ErrorText message={failure} />{/each}
    <ErrorText message={giving.error} />
  {/if}
</section>

<style>
  .grantees {
    display: grid;
    gap: 12px;
    max-width: 480px;
    margin-top: 16px;
  }

  h4 {
    margin: 0;
  }
</style>
