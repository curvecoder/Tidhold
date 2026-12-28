<script lang="ts">
  import { onMount, tick } from 'svelte'
  import ChevronRight from '@lucide/svelte/icons/chevron-right'
  import { type ApiClient } from '../lib/api'
  import type { CreatedUser, IssuedAccountLink, SettingView, UserSummary } from '../lib/contracts'
  import { onSubmit } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { accountDefaults, limitSetting, usageText } from '../lib/quotas'
  import { accountLinkUrl } from '../lib/router'
  import { Reauthentication } from '../lib/reauthentication.svelte'
  import { Task } from '../lib/task.svelte'
  import { accountLabel, secondFactors, userStatus } from '../lib/users'
  import DeletedAccountsPanel from './DeletedAccountsPanel.svelte'
  import ErrorText from './ErrorText.svelte'
  import LinkBox from './LinkBox.svelte'
  import ReauthenticationDialog from './ReauthenticationDialog.svelte'
  import UserDetailsPanel from './UserDetailsPanel.svelte'

  let { api }: { api: ApiClient } = $props()

  let users = $state<UserSummary[]>([])
  let userName = $state('')
  let displayName = $state('')
  let isAdministrator = $state(false)
  let serviceName = $state('')
  let issued = $state<{ label: string; link: IssuedAccountLink } | null>(null)
  let deletions = $state(0)
  let selectedId = $state<string | null>(null)
  let defaults = $state<{ quotaBytes: number | null; permits: number | null }>({ quotaBytes: null, permits: null })
  let heading: HTMLHeadingElement | undefined = $state()
  const openers: Record<string, HTMLButtonElement> = {}
  const creating = new Task()
  const creatingService = new Task()
  const sensitive = new Reauthentication(creating)
  const acting = new Task()
  const reading = new Task()

  // The panel follows the list, so each reload after an action shows the account's new values.
  const selected = $derived(users.find((user) => user.id === selectedId))

  async function load() {
    users = await api.get<UserSummary[]>('/api/admin/users')
  }

  async function create() {
    const request = { userName, displayName, isAdministrator }
    await sensitive.run(async () => {
      const result = await api.post<CreatedUser>('/api/admin/users', request)
      issued = { label: t('users.invitation-link', { name: result.user.userName }), link: result.link }
      userName = displayName = ''
      isAdministrator = false
      await acting.run(load)
    })
  }

  async function createService() {
    if (await creatingService.run(async () => void (await api.post('/api/admin/service-accounts', { displayName: serviceName })))) {
      serviceName = ''
      await acting.run(load)
    }
  }

  async function close() {
    const id = selectedId
    selectedId = null
    await tick()
    if (id !== null) {
      openers[id]?.focus()
    }
  }

  async function deleted() {
    await load()
    deletions++
    selectedId = null
    await tick()
    heading?.focus()
  }

  onMount(() => {
    void acting.run(load)
    // The defaults only feed the hints of the limit fields. A failure shows above the table and the hints stay general.
    void reading.run(async () => {
      defaults = accountDefaults(await api.get<SettingView[]>('/api/admin/settings'))
    })
  })
</script>

<section class="card">
  <h3>{t('users.new-title')}</h3>
  <form class="inline" onsubmit={onSubmit(create)}>
    <label>{t('users.user-name')} <input bind:value={userName} required autocomplete="off" /></label>
    <label>{t('users.display-name')} <input bind:value={displayName} required autocomplete="off" /></label>
    <label class="check"><input type="checkbox" bind:checked={isAdministrator} /> {t('users.administrator')}</label>
    <button disabled={creating.busy}>{t('users.create')}</button>
  </form>
  <ErrorText message={creating.error} />
  {#if issued}
    <LinkBox label={issued.label} url={accountLinkUrl(location.origin, issued.link.token)} expiresAt={issued.link.expiresAt} />
  {/if}
</section>

<section class="card" data-testid="new-service-account">
  <h3>{t('users.new-service-title')}</h3>
  <p class="muted">{t('users.new-service-explanation')}</p>
  <form class="inline" onsubmit={onSubmit(createService)}>
    <label>{t('users.service-name')} <input bind:value={serviceName} required autocomplete="off" placeholder={t('users.service-name-example')} /></label>
    <button disabled={creatingService.busy}>{t('users.service-create')}</button>
  </form>
  <ErrorText message={creatingService.error} />
</section>

<section class="card">
  <h3 bind:this={heading} tabindex="-1">{t('users.title')}</h3>
  <ErrorText message={acting.error} />
  <ErrorText message={reading.error} />
  <table aria-label={t('users.title')}>
    <thead>
      <tr>
        <th>{t('users.column.user')}</th>
        <th class="detail">{t('users.column.status')}</th>
        <th class="detail">{t('users.column.storage')}</th>
        <th class="detail">{t('users.column.second-factors')}</th>
        <th class="open"><span class="visually-hidden">{t('users.column.details')}</span></th>
      </tr>
    </thead>
    <tbody>
      {#each users as user (user.id)}
        <tr class="user" class:selected={user.id === selectedId}>
          <td>
            <span class="name">{user.displayName}</span>
            {#if user.isAdministrator}<span class="role">{t('users.administrator')}</span>{/if}
            {#if user.isServiceAccount}<span class="role">{t('users.service-badge')}</span>{/if}
            <br />{#if !user.isServiceAccount}<span class="muted">{user.userName}</span>{/if}
            <span class="details">{userStatus(user)} · {usageText(user.usedBytes, user.limitBytes)}</span>
          </td>
          <td class="detail">{userStatus(user)}</td>
          <td class="detail">
            {usageText(user.usedBytes, user.limitBytes)}
            {#if user.quotaBytes !== null}<br /><span class="muted">{t('users.own-limit', { limit: limitSetting(user.quotaBytes) })}</span>{/if}
            {#if user.requestLimit !== null}<br /><span class="muted">{t('users.own-request-limit', { limit: user.requestLimit })}</span>{/if}
          </td>
          <td class="detail">{secondFactors(user)}</td>
          <td class="open">
            <!-- The button stretches over the whole row, so a click anywhere on it opens the panel. -->
            <button
              type="button"
              class="icon"
              bind:this={openers[user.id]}
              onclick={() => (selectedId = user.id)}
              aria-label={t('users.open', { name: accountLabel(user) })}
              title={t('users.open', { name: accountLabel(user) })}
            >
              <ChevronRight size={18} strokeWidth={1.5} aria-hidden="true" />
            </button>
          </td>
        </tr>
      {/each}
    </tbody>
  </table>
</section>

{#if sensitive.waiting}
  <ReauthenticationDialog {api} onConfirmed={() => sensitive.confirmed()} onCancel={() => sensitive.cancel()} />
{/if}

{#if selected}
  {#key selected.id}
    <UserDetailsPanel {api} user={selected} {defaults} onChanged={load} onDeleted={deleted} onClose={close} />
  {/key}
{/if}

{#key deletions}
  <DeletedAccountsPanel {api} />
{/key}

<style>
  h3:focus {
    outline: none;
  }

  .user {
    position: relative;
    cursor: pointer;
  }

  .user:hover td,
  .user.selected td {
    background: var(--sunken);
  }

  .name {
    font-weight: 600;
  }

  .role {
    margin-left: 8px;
    padding: 0 6px;
    font-size: 12px;
    line-height: 18px;
    color: var(--secondary);
    border: 1px solid var(--border-strong);
    border-radius: 4px;
    white-space: nowrap;
  }

  th.open,
  td.open {
    width: 32px;
    text-align: right;
  }

  td.open button::after {
    content: '';
    position: absolute;
    inset: 0;
  }

  .details {
    display: none;
    margin-top: 4px;
    color: var(--muted);
    font-size: 12px;
  }

  @media (max-width: 40rem) {
    .detail {
      display: none;
    }

    .details {
      display: block;
    }
  }
</style>
