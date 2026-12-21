<script lang="ts">
  import { onMount } from 'svelte'
  import { apiPath, type ApiClient } from '../lib/api'
  import type { CreatedUser, IssuedAccountLink, UserSummary } from '../lib/contracts'
  import { formatDateTime, onSubmit } from '../lib/forms'
  import { t, tn } from '../lib/i18n.svelte'
  import { limitSetting, parseLimit, usageText } from '../lib/quotas'
  import { accountLinkUrl } from '../lib/router'
  import { Task } from '../lib/task.svelte'
  import DeletedAccountsPanel from './DeletedAccountsPanel.svelte'
  import ErrorText from './ErrorText.svelte'
  import LinkBox from './LinkBox.svelte'

  let { api }: { api: ApiClient } = $props()

  let users = $state<UserSummary[]>([])
  let userName = $state('')
  let displayName = $state('')
  let isAdministrator = $state(false)
  let issued = $state<{ label: string; link: IssuedAccountLink } | null>(null)
  let deletions = $state(0)
  const creating = new Task()
  const acting = new Task()

  async function load() {
    users = await api.get<UserSummary[]>('/api/admin/users')
  }

  async function create() {
    const created = await creating.run(async () => {
      const result = await api.post<CreatedUser>('/api/admin/users', { userName, displayName, isAdministrator })
      issued = { label: t('users.invitation-link', { name: result.user.userName }), link: result.link }
    })
    if (created) {
      userName = displayName = ''
      isAdministrator = false
      await acting.run(load)
    }
  }

  async function issueResetLink(user: UserSummary) {
    await acting.run(async () => {
      const link = await api.post<IssuedAccountLink>(apiPath('admin', 'users', user.id, 'reset-link'))
      issued = { label: t('users.reset-link-label', { name: user.userName }), link }
    })
  }

  async function change(user: UserSummary, action: string, question: string) {
    if (confirm(question)) {
      await acting.run(async () => {
        await api.post(apiPath('admin', 'users', user.id, ...action.split('/')))
        await load()
      })
    }
  }

  async function setLimit(user: UserSummary) {
    const current = user.quotaBytes === null ? '' : user.quotaBytes === 0 ? '0' : limitSetting(user.quotaBytes)
    const answer = prompt(t('users.limit-prompt', { name: user.userName }), current)
    if (answer === null) {
      return
    }

    await acting.run(async () => {
      const bytes = parseLimit(answer)
      if (bytes === undefined) {
        throw new Error(t('users.limit-invalid'))
      }

      await api.put(apiPath('admin', 'users', user.id, 'quota'), { bytes })
      await load()
    })
  }

  async function setRequestLimit(user: UserSummary) {
    const answer = prompt(t('users.request-limit-prompt', { name: user.userName }), user.requestLimit?.toString() ?? '')
    if (answer === null) {
      return
    }

    await acting.run(async () => {
      const text = answer.trim()
      if (text !== '' && !/^\d+$/.test(text)) {
        throw new Error(t('users.request-limit-invalid'))
      }

      await api.put(apiPath('admin', 'users', user.id, 'request-limit'), { permits: text === '' ? null : Number(text) })
      await load()
    })
  }

  async function remove(user: UserSummary) {
    const question = t('users.delete-confirm', { name: user.userName })
    if (confirm(question)) {
      await acting.run(async () => {
        await api.delete(apiPath('admin', 'users', user.id))
        await load()
        deletions++
      })
    }
  }

  function secondFactors(user: UserSummary): string {
    const factors = [user.twoFactorEnabled ? t('users.authenticator-app') : '', user.passkeyCount > 0 ? tn('users.passkeys', user.passkeyCount) : '']
    return factors.filter(Boolean).join(', ') || t('users.none')
  }

  function status(user: UserSummary): string {
    if (user.isDisabled) {
      return t('users.status.disabled')
    }

    if (user.invitationPending) {
      return t('users.status.invited')
    }

    return user.lockedUntil === null ? t('users.status.active') : t('users.status.locked', { date: formatDateTime(user.lockedUntil) })
  }

  onMount(() => {
    void acting.run(load)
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

<section class="card">
  <h3>{t('users.title')}</h3>
  <ErrorText message={acting.error} />
  <table aria-label={t('users.title')}>
    <thead><tr><th>{t('users.column.user')}</th><th class="detail">{t('users.column.status')}</th><th class="detail">{t('users.column.storage')}</th><th class="detail">{t('users.column.second-factors')}</th><th>{t('users.column.actions')}</th></tr></thead>
    <tbody>
      {#each users as user (user.id)}
        <tr>
          <td>
            <strong>{user.displayName}</strong><br /><span class="muted">{user.userName}</span>
            {#if user.isAdministrator}<br /><span class="muted">{t('users.administrator')}</span>{/if}
            <span class="details">{status(user)} · {usageText(user.usedBytes, user.limitBytes)}</span>
          </td>
          <td class="detail">{status(user)}</td>
          <td class="detail">
            {usageText(user.usedBytes, user.limitBytes)}
            {#if user.quotaBytes !== null}<br /><span class="muted">{t('users.own-limit', { limit: limitSetting(user.quotaBytes) })}</span>{/if}
            {#if user.requestLimit !== null}<br /><span class="muted">{t('users.own-request-limit', { limit: user.requestLimit })}</span>{/if}
          </td>
          <td class="detail">{secondFactors(user)}</td>
          <td class="actions">
            <button type="button" class="secondary" disabled={acting.busy} onclick={() => issueResetLink(user)}>{t('users.reset-link')}</button>
            {#if user.isDisabled}
              <button type="button" class="secondary" disabled={acting.busy} onclick={() => change(user, 'enable', t('users.enable-confirm', { name: user.userName }))}>{t('users.enable')}</button>
            {:else}
              <button type="button" class="danger" disabled={acting.busy} onclick={() => change(user, 'disable', t('users.disable-confirm', { name: user.userName }))}>{t('users.disable')}</button>
            {/if}
            {#if user.isAdministrator}
              <button type="button" class="secondary" disabled={acting.busy} onclick={() => change(user, 'administrator/revoke', t('users.revoke-admin-confirm', { name: user.userName }))}>{t('users.revoke-admin')}</button>
            {:else}
              <button type="button" class="secondary" disabled={acting.busy} onclick={() => change(user, 'administrator/grant', t('users.grant-admin-confirm', { name: user.userName }))}>{t('users.grant-admin')}</button>
            {/if}
            {#if user.twoFactorEnabled || user.passkeyCount > 0}
              <button type="button" class="danger" disabled={acting.busy} onclick={() => change(user, 'second-factors/reset', t('users.reset-factors-confirm', { name: user.userName }))}>{t('users.reset-factors')}</button>
            {/if}
            <button type="button" class="secondary" disabled={acting.busy} onclick={() => setLimit(user)}>{t('users.storage-limit')}</button>
            <button type="button" class="secondary" disabled={acting.busy} onclick={() => setRequestLimit(user)}>{t('users.request-limit')}</button>
            <button type="button" class="danger" disabled={acting.busy} onclick={() => remove(user)}>{t('users.delete')}</button>
          </td>
        </tr>
      {/each}
    </tbody>
  </table>
</section>

{#key deletions}
  <DeletedAccountsPanel {api} />
{/key}

<style>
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

    td.actions {
      display: flex;
      flex-direction: column;
      align-items: stretch;
    }
  }
</style>
