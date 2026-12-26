<script lang="ts">
  import { onMount } from 'svelte'
  import type { ApiClient } from '../lib/api'
  import { davAddress, davFileAddress, davSharesAddress, newestFirst } from '../lib/apppasswords'
  import type { AppPassword, CreatedAppPassword } from '../lib/contracts'
  import { formatDateTime, onSubmit } from '../lib/forms'
  import { joinPath } from '../lib/files'
  import { t } from '../lib/i18n.svelte'
  import { PendingQuestion } from '../lib/questions.svelte'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'
  import FolderPicker from './FolderPicker.svelte'
  import QuestionDialog from './QuestionDialog.svelte'

  let { api, userName, calendarsOn = false }: { api: ApiClient; userName: string; calendarsOn?: boolean } = $props()

  let passwords = $state<AppPassword[]>([])
  let name = $state('')
  let currentPassword = $state('')
  // What the password is limited to: a folder, or a file picked in it. The password always opens the folder, because apps
  // write a temporary file beside the one they save.
  let folder = $state('')
  let file = $state<string | null>(null)
  let picking = $state(false)
  let createdFile = $state<string | null>(null)
  let scope = $state<AppPassword['scope']>('files')
  let created = $state<CreatedAppPassword | null>(null)
  let copied = $state(false)
  const loading = new Task()
  const creating = new Task()
  const revoking = new Task()
  const address = davAddress(window.location.origin)
  const sharesAddress = davSharesAddress(window.location.origin)

  async function load() {
    await loading.run(async () => {
      passwords = newestFirst(await api.get<AppPassword[]>('/api/account/app-passwords'))
    })
  }

  async function create() {
    created = null
    createdFile = null
    copied = false
    let result: CreatedAppPassword | null = null
    const request = async () => {
      const limitedTo = scope === 'files' && folder !== '' ? folder : null
      result = await api.post<CreatedAppPassword>('/api/account/app-passwords', { name, currentPassword, folder: limitedTo, scope })
    }
    if (await creating.run(request)) {
      created = result
      createdFile = scope === 'files' ? file : null
      name = currentPassword = ''
      choose('', null)
      scope = 'files'
      await load()
    }
  }

  function choose(chosenFolder: string, chosenFile: string | null) {
    folder = chosenFolder
    file = chosenFile
    picking = false
  }

  async function copy() {
    if (created) {
      await navigator.clipboard.writeText(created.password)
      copied = true
    }
  }

  const questions = new PendingQuestion()

  function revoke(password: AppPassword) {
    questions.ask({
      title: t('app-passwords.revoke-confirm', { name: password.name }),
      message: t('app-passwords.revoke-detail'),
      confirmLabel: t('app-passwords.revoke'),
      danger: true,
      run: async () => {
        if (await revoking.run(() => api.delete(`/api/account/app-passwords/${password.id}`))) {
          if (created?.id === password.id) {
            created = null
          }

          await load()
        }
      },
    })
  }

  onMount(() => {
    void load()
  })
</script>

<section class="card" data-testid="app-passwords">
  <h3>{t('app-passwords.title')}</h3>
  <p class="muted">{t('app-passwords.explanation')}</p>
  <dl class="connection">
    <dt>{t('app-passwords.address')}</dt>
    <dd><code>{address}</code></dd>
    <dt>{t('app-passwords.shares-address')}</dt>
    <dd><code>{sharesAddress}</code></dd>
    <dt>{t('app-passwords.user-name')}</dt>
    <dd><code>{userName}</code></dd>
  </dl>
  <ErrorText message={loading.error} />
  {#if passwords.length > 0}
    <ul class="passwords">
      {#each passwords as password (password.id)}
        <li>
          <span class="name">{password.name}</span>
          {#if password.scope === 'calendars'}
            <span class="muted">{t('app-passwords.calendars-only')}</span>
          {:else if password.folder !== null && password.folderDetached}
            <span class="detached">{t('app-passwords.folder-detached', { folder: password.folder })}</span>
          {:else}
            <span class="muted">{password.folder === null ? t('app-passwords.all-files') : t('app-passwords.folder-only', { folder: password.folder })}</span>
          {/if}
          <span class="muted">
            {password.lastUsedAt === null
              ? t('app-passwords.never-used', { date: formatDateTime(password.createdAt) })
              : t('app-passwords.last-used', { date: formatDateTime(password.lastUsedAt) })}
          </span>
          <button type="button" class="danger" disabled={revoking.busy} onclick={() => revoke(password)}>{t('app-passwords.revoke')}</button>
        </li>
      {/each}
    </ul>
  {:else if !loading.busy}
    <p class="muted">{t('app-passwords.none')}</p>
  {/if}
  <ErrorText message={revoking.error} />
  {#if created}
    <div class="created" role="status">
      <p>{t('app-passwords.created', { name: created.name })}</p>
      <code class="secret" data-testid="new-app-password">{created.password}</code>
      {#if createdFile !== null}
        <p>{t('app-passwords.file-address', { name: createdFile })} <code>{davFileAddress(window.location.origin, createdFile)}</code></p>
      {/if}
      <div class="actions">
        <button type="button" class="secondary" onclick={copy}>{copied ? t('link-box.copied') : t('link-box.copy')}</button>
      </div>
    </div>
  {/if}
  <form onsubmit={onSubmit(create)}>
    <label>{t('app-passwords.name')} <input bind:value={name} required maxlength="100" placeholder={t('app-passwords.name-example')} /></label>
    {#if calendarsOn}
      <label>
        {t('app-passwords.opens')}
        <select bind:value={scope}>
          <option value="files">{t('app-passwords.scope-files')}</option>
          <option value="calendars">{t('app-passwords.scope-calendars')}</option>
        </select>
      </label>
    {/if}
    {#if scope === 'files'}
      <div class="limit" role="group" aria-labelledby="app-password-limit" aria-describedby="app-password-folder-hint">
        <span id="app-password-limit">{t('app-passwords.folder')}</span>
        <span class="chosen">{file === null ? folder || t('app-passwords.nothing-chosen') : joinPath(folder, file)}</span>
        <button type="button" class="secondary" onclick={() => (picking = true)}>{t('app-passwords.choose')}</button>
        {#if folder !== '' || file !== null}
          <button type="button" class="secondary" onclick={() => choose('', null)}>{t('app-passwords.clear')}</button>
        {/if}
      </div>
      <p class="muted" id="app-password-folder-hint">
        {#if file === null}
          {t('app-passwords.folder-hint')}
        {:else if folder === ''}
          {t('app-passwords.file-top-hint', { name: file })}
        {:else}
          {t('app-passwords.file-hint', { folder })}
        {/if}
      </p>
    {/if}
    <label>{t('password.current')} <input type="password" bind:value={currentPassword} required autocomplete="current-password" /></label>
    <ErrorText message={creating.error} />
    <div class="actions"><button disabled={creating.busy}>{t('app-passwords.create')}</button></div>
  </form>
</section>

{#if picking}
  <FolderPicker
    {api}
    title={t('app-passwords.choose')}
    confirmLabel={t('picker.choose')}
    rootName={t('files.home')}
    onPick={(target) => choose(target, null)}
    onPickFile={choose}
    onCancel={() => (picking = false)}
  />
{/if}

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

  .passwords {
    list-style: none;
    padding: 0;
    margin: 0 0 16px;
    display: grid;
    gap: 8px;
  }

  .passwords li {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 8px 12px;
  }

  .detached {
    color: var(--danger);
  }

  .name {
    font-weight: 500;
  }

  .passwords button {
    margin-left: auto;
  }

  .limit {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 8px 12px;
  }

  .chosen {
    font-weight: 500;
    overflow-wrap: anywhere;
  }

  .created {
    display: grid;
    gap: 8px;
    margin-bottom: 16px;
  }

  .secret {
    font-size: 1.05rem;
    letter-spacing: 0.02em;
    overflow-wrap: anywhere;
  }
</style>
