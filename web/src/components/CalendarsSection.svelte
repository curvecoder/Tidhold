<script lang="ts">
  import { onMount } from 'svelte'
  import { apiPath, type ApiClient } from '../lib/api'
  import { collectionAddress, groupByKind, importAccept, importReasonKey, pimAddress } from '../lib/collections'
  import type { CollectionList, DirectoryResult, GrantSummary, ImportReport, OwnedCollection } from '../lib/contracts'
  import { onSubmit } from '../lib/forms'
  import { t, tn } from '../lib/i18n.svelte'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'
  import { PendingQuestion } from '../lib/questions.svelte'
  import QuestionDialog from './QuestionDialog.svelte'

  let { api, userName }: { api: ApiClient; userName: string } = $props()

  let list = $state<CollectionList | null>(null)
  let kind = $state<OwnedCollection['kind']>('calendar')
  let name = $state('')
  let renaming = $state<string | null>(null)
  let newName = $state('')
  let sharing = $state<string | null>(null)
  let query = $state('')
  let found = $state<DirectoryResult | null>(null)
  let chosen = $state('')
  let right = $state<'read' | 'write'>('read')
  const task = new Task()
  const importTask = new Task()
  let picker = $state<HTMLInputElement | null>(null)
  let importTarget = $state<Pick<OwnedCollection, 'id' | 'kind' | 'name'> | null>(null)
  let importing = $state<string | null>(null)
  let imported = $state<{ id: string; file: string; name: string; report: ImportReport } | null>(null)
  const origin = window.location.origin
  const owned = $derived(groupByKind(list?.owned ?? []))

  async function load() {
    list = await api.get<CollectionList>('/api/collections')
  }

  async function create() {
    if (await task.run(() => api.post('/api/collections', { kind, name: name.trim() }))) {
      name = ''
      await task.run(load)
    }
  }

  function startRenaming(collection: OwnedCollection) {
    renaming = collection.id
    newName = collection.name
  }

  async function rename(collection: OwnedCollection) {
    if (await task.run(() => api.put(apiPath('collections', collection.id), { name: newName.trim() }))) {
      renaming = null
      await task.run(load)
    }
  }

  const questions = new PendingQuestion()

  function remove(collection: OwnedCollection) {
    questions.ask({
      title: t('calendars.delete-confirm', { name: collection.name }),
      message: t('calendars.delete-detail'),
      confirmLabel: t('calendars.delete'),
      danger: true,
      run: async () => {
        if (await task.run(() => api.delete(apiPath('collections', collection.id)))) {
          await task.run(load)
        }
      },
    })
  }

  function toggleSharing(collection: OwnedCollection) {
    sharing = sharing === collection.id ? null : collection.id
    query = ''
    found = null
  }

  async function search() {
    await task.run(async () => {
      found = await api.get<DirectoryResult>(`/api/directory?query=${encodeURIComponent(query.trim())}`)
      chosen = ''
    })
  }

  async function give(collection: OwnedCollection) {
    const [granteeKind, id] = chosen.split(':')
    if (id === undefined) {
      return
    }

    if (await task.run(() => api.put(apiPath('collections', collection.id, 'grants'), { kind: granteeKind, id, right }))) {
      found = null
      query = ''
      await task.run(load)
    }
  }

  async function revoke(collection: OwnedCollection, grant: GrantSummary) {
    if (await task.run(() => api.delete(apiPath('collections', collection.id, 'grants', grant.kind, grant.id)))) {
      await task.run(load)
    }
  }

  function chooseImport(collection: Pick<OwnedCollection, 'id' | 'kind' | 'name'>) {
    if (picker === null) {
      return
    }

    importTarget = collection
    picker.accept = importAccept(collection.kind)
    picker.value = ''
    picker.click()
  }

  async function importFile(event: Event) {
    const file = (event.currentTarget as HTMLInputElement).files?.[0]
    const target = importTarget
    if (file === undefined || target === null) {
      return
    }

    imported = null
    importing = target.id
    await importTask.run(async () => {
      const report = await api.postFile<ImportReport>(apiPath('collections', target.id, 'import'), file)
      imported = { id: target.id, file: file.name, name: target.name, report }
    })
    importing = null
  }

  function kindName(collectionKind: OwnedCollection['kind']): string {
    return collectionKind === 'calendar' ? t('calendars.kind.calendar') : t('calendars.kind.addressbook')
  }

  function rightName(given: GrantSummary['right']): string {
    return given === 'read' ? t('share-panel.right.read') : t('share-panel.right.write')
  }

  function granteeName(grant: GrantSummary): string {
    return grant.kind === 'group' ? t('share-panel.group-name', { name: grant.name }) : grant.name
  }

  onMount(() => {
    void task.run(load)
  })
</script>

<!-- The screen around it carries the title, from the side bar's item. -->
<section class="card" data-testid="calendars" aria-label={t('calendars.title')}>
  <p class="muted">{t('calendars.explanation')}</p>
  <dl class="connection">
    <dt>{t('calendars.address')}</dt>
    <dd><code>{pimAddress(origin)}</code></dd>
    <dt>{t('app-passwords.user-name')}</dt>
    <dd><code>{userName}</code></dd>
  </dl>
  <ErrorText message={task.error} />
  <h3>{t('calendars.mine')}</h3>
  <ul class="collections">
    {#each owned as collection (collection.id)}
      <li data-testid="collection">
        <div class="line">
          <div class="label">
            <div class="title">
              <span class="name">{collection.name}</span>
              <span class="muted">{kindName(collection.kind)}</span>
            </div>
            <code class="address">{collectionAddress(origin, collection.href)}</code>
          </div>
          <span class="buttons">
            <button type="button" class="secondary" disabled={importing !== null} onclick={() => chooseImport(collection)}>{t('calendars.import')}</button>
            <button type="button" class="secondary" onclick={() => startRenaming(collection)}>{t('calendars.rename')}</button>
            <button type="button" class="secondary" onclick={() => toggleSharing(collection)} aria-expanded={sharing === collection.id}>{t('calendars.share')}</button>
            <button type="button" class="danger" disabled={task.busy} onclick={() => remove(collection)}>{t('calendars.delete')}</button>
          </span>
        </div>
        {@render importStatus(collection.id)}
        {#if collection.grants.length > 0}
          <ul class="grants" aria-label={t('share-panel.people')}>
            {#each collection.grants as grant (`${grant.kind}:${grant.id}`)}
              <li>
                <span>{granteeName(grant)}</span>
                <span class="muted">{rightName(grant.right)}</span>
                <button type="button" class="secondary" onclick={() => revoke(collection, grant)} aria-label={t('share-panel.remove-label', { name: grant.name })}>{t('share-panel.remove')}</button>
              </li>
            {/each}
          </ul>
        {/if}
        {#if renaming === collection.id}
          <form class="inline" onsubmit={onSubmit(() => rename(collection))}>
            <label>{t('calendars.new-name')} <input bind:value={newName} required maxlength="100" /></label>
            <button type="submit" disabled={task.busy}>{t('calendars.save')}</button>
            <button type="button" class="secondary" onclick={() => (renaming = null)}>{t('calendars.cancel')}</button>
          </form>
        {/if}
        {#if sharing === collection.id}
          <form class="inline" onsubmit={onSubmit(search)}>
            <label>{t('share-panel.find')} <input bind:value={query} required /></label>
            <button type="submit" class="secondary" disabled={task.busy}>{t('share-panel.search')}</button>
          </form>
          {#if found !== null}
            {#if found.users.length + found.groups.length === 0}
              <p class="muted">{t('share-panel.no-match')}</p>
            {:else}
              <form class="inline" onsubmit={onSubmit(() => give(collection))}>
                <label>
                  {t('share-panel.give-access-to')}
                  <select bind:value={chosen} required>
                    <option value="" disabled>{t('share-panel.choose')}</option>
                    {#each found.users as user (user.id)}
                      <option value={`user:${user.id}`}>{user.displayName}</option>
                    {/each}
                    {#each found.groups as group (group.id)}
                      <option value={`group:${group.id}`}>{t('share-panel.group-name', { name: group.name })}</option>
                    {/each}
                  </select>
                </label>
                <label>
                  {t('share-panel.right-to-give')}
                  <select bind:value={right}>
                    <option value="read">{t('share-panel.right.read')}</option>
                    <option value="write">{t('share-panel.right.write')}</option>
                  </select>
                </label>
                <button type="submit" disabled={task.busy}>{t('share-panel.give-access')}</button>
              </form>
            {/if}
          {/if}
        {/if}
      </li>
    {/each}
  </ul>
  <form class="inline" onsubmit={onSubmit(create)}>
    <label>
      {t('calendars.new-kind')}
      <select bind:value={kind}>
        <option value="calendar">{t('calendars.kind.calendar')}</option>
        <option value="addressbook">{t('calendars.kind.addressbook')}</option>
      </select>
    </label>
    <label>{t('calendars.new-name')} <input bind:value={name} required maxlength="100" /></label>
    <button type="submit" disabled={task.busy}>{t('calendars.create')}</button>
  </form>
  <h3>{t('calendars.shared-title')}</h3>
  {#if (list?.shared ?? []).length === 0}
    <p class="muted">{t('calendars.none-shared')}</p>
  {:else}
    <ul class="collections">
      {#each list?.shared ?? [] as collection (collection.id)}
        <li data-testid="shared-collection">
          <div class="line">
            <span class="name">{collection.name}</span>
            <span class="muted">{kindName(collection.kind)}</span>
            <span class="muted">{t('calendars.shared-by', { owner: collection.ownerName })}</span>
            <span class="muted">{rightName(collection.right)}</span>
            {#if collection.right === 'write'}
              <span class="buttons">
                <button type="button" class="secondary" disabled={importing !== null} onclick={() => chooseImport(collection)}>{t('calendars.import')}</button>
              </span>
            {/if}
          </div>
          <code class="address">{collectionAddress(origin, collection.href)}</code>
          {@render importStatus(collection.id)}
        </li>
      {/each}
    </ul>
  {/if}
  <input bind:this={picker} class="visually-hidden" type="file" tabindex="-1" aria-label={t('calendars.import.choose')} onchange={importFile} />
</section>

{#snippet importStatus(id: string)}
  {#if importing === id}
    <p class="muted" role="status">{t('calendars.import.running')}</p>
  {/if}
  {#if importTarget?.id === id && importing === null}
    <ErrorText message={importTask.error} />
  {/if}
  {#if imported !== null && imported.id === id}
    {@const report = imported.report}
    <div class="import-report" data-testid="import-report" role="status">
      <p class="name">{t('calendars.import.title', { file: imported.file, name: imported.name })}</p>
      <ul>
        <li>{tn('calendars.import.added', report.imported)}</li>
        {#if report.updated > 0}
          <li>{tn('calendars.import.updated', report.updated)}</li>
        {/if}
        {#if report.unchanged > 0}
          <li>{tn('calendars.import.unchanged', report.unchanged)}</li>
        {/if}
        {#if report.refusedCount > 0}
          <li>{tn('calendars.import.refused', report.refusedCount)}</li>
        {/if}
      </ul>
      {#if report.stopped === 'quota'}
        <p class="error">{tn('calendars.import.stopped-quota', report.notImported)}</p>
      {:else if report.stopped === 'collection-full'}
        <p class="error">{tn('calendars.import.stopped-full', report.notImported)}</p>
      {/if}
      {#if report.refused.length > 0}
        <ul class="refusals" aria-label={t('calendars.import.refusals')}>
          {#each report.refused as refusal (refusal.position)}
            <li>
              <span class="name">{refusal.label === '' ? t('calendars.import.item', { position: refusal.position }) : refusal.label}</span>
              <span class="muted">{t(importReasonKey(refusal.reason))}</span>
            </li>
          {/each}
        </ul>
        {#if report.refusedCount > report.refused.length}
          <p class="muted">{tn('calendars.import.more', report.refusedCount - report.refused.length)}</p>
        {/if}
      {/if}
    </div>
  {/if}
{/snippet}

<QuestionDialog pending={questions} />

<style>
  .connection {
    display: grid;
    grid-template-columns: auto 1fr;
    gap: 4px 12px;
    margin: 0 0 16px;
  }

  .connection dd {
    margin: 0;
    overflow-wrap: anywhere;
  }

  .collections,
  .grants {
    list-style: none;
    padding: 0;
    margin: 0 0 16px;
    display: grid;
    gap: 12px;
  }

  .grants {
    gap: 4px;
    margin: 4px 0 0;
  }

  .line,
  .title,
  .grants li {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 8px 12px;
  }

  /* The buttons sit beside the name and the address together, centred on both: centred on the name alone, they hung
     between the two lines. */
  .label {
    display: grid;
    gap: 4px;
    min-width: 0;
    flex: 1 1 320px;
  }

  .title {
    gap: 4px 12px;
  }

  form + h3 {
    margin-top: 16px;
  }

  .name {
    font-weight: 500;
  }

  .buttons {
    margin-left: auto;
    display: flex;
    gap: 8px;
  }

  .import-report {
    margin-top: 8px;
    padding: 8px 12px;
    border-left: 3px solid var(--accent);
  }

  .import-report p {
    margin: 0 0 4px;
  }

  .import-report ul {
    margin: 0 0 4px;
    padding-left: 20px;
  }

  .refusals li {
    overflow-wrap: anywhere;
  }

  .address {
    display: block;
    overflow-wrap: anywhere;
    font-size: 0.85rem;
  }
</style>
