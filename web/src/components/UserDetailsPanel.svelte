<script lang="ts">
  import { onMount } from 'svelte'
  import X from '@lucide/svelte/icons/x'
  import { apiPath, type ApiClient } from '../lib/api'
  import type { IssuedAccountLink, UserSummary } from '../lib/contracts'
  import { formatSize } from '../lib/files'
  import { onSubmit } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { limitFields, limitFromFields, limitUnits, parseRequestLimit, usageText, type LimitUnit } from '../lib/quotas'
  import { accountLinkUrl } from '../lib/router'
  import { Reauthentication } from '../lib/reauthentication.svelte'
  import { Task } from '../lib/task.svelte'
  import { accountLabel, apiTokensText, hasSecondFactors, panelParts, secondFactors, userStatus } from '../lib/users'
  import ConfirmDialog from './ConfirmDialog.svelte'
  import ErrorText from './ErrorText.svelte'
  import LinkBox from './LinkBox.svelte'
  import ReauthenticationDialog from './ReauthenticationDialog.svelte'
  import ServiceAccountTokens from './ServiceAccountTokens.svelte'

  type Question = { title: string; message: string; confirmLabel: string; danger: boolean; run: () => Promise<void> }

  let {
    api,
    user,
    defaults,
    onChanged,
    onDeleted,
    onClose,
  }: {
    api: ApiClient
    user: UserSummary
    defaults: { quotaBytes: number | null; permits: number | null }
    onChanged: () => Promise<void>
    onDeleted: () => Promise<void>
    onClose: () => void
  } = $props()

  const id = $props.id()
  const parts = $derived(panelParts(user))
  const label = $derived(accountLabel(user))
  const acting = new Task()
  const sensitive = new Reauthentication(acting)
  let dialog: HTMLDialogElement | undefined = $state()
  let closeButton: HTMLButtonElement | undefined = $state()
  let question = $state<Question | null>(null)
  let resetLink = $state<IssuedAccountLink | null>(null)

  let amount = $state('')
  let unit = $state<LimitUnit>('GB')
  let permits = $state('')
  let amountError = $state('')
  let permitsError = $state('')
  let limitsSaved = $state(false)

  /** The limit fields as the account has them now, after opening or after a save the server may have normalised. */
  function fillLimits() {
    const fields = limitFields(user.quotaBytes)
    amount = fields.amount
    unit = fields.unit
    permits = user.requestLimit?.toString() ?? ''
  }

  fillLimits()

  const storageHint = $derived(
    defaults.quotaBytes === null
      ? t('users.storage-hint-unknown')
      : defaults.quotaBytes === 0
        ? t('users.storage-hint-no-default')
        : t('users.storage-hint', { limit: formatSize(defaults.quotaBytes) }),
  )
  const requestHint = $derived(defaults.permits === null ? t('users.request-hint-unknown') : t('users.request-hint', { limit: defaults.permits }))

  onMount(() => {
    // The modal dialog keeps the table behind it out of reach of the keyboard, and Escape closes it natively.
    dialog?.showModal()
    closeButton?.focus()
  })

  function ask(next: Question) {
    acting.error = ''
    question = next
  }

  async function answer() {
    const current = question
    if (current === null) {
      return
    }

    await sensitive.run(current.run)
    question = null
  }

  /** Posts an action on the account, then reloads the list so the panel shows the new state. */
  function post(...action: string[]): () => Promise<void> {
    return async () => {
      await api.post(apiPath('admin', 'users', user.id, ...action))
      await onChanged()
    }
  }

  function askRole() {
    const name = label
    ask(
      user.isAdministrator
        ? { title: t('users.revoke-admin-confirm', { name }), message: t('users.revoke-admin-detail'), confirmLabel: t('users.revoke-admin'), danger: false, run: post('administrator', 'revoke') }
        : { title: t('users.grant-admin-confirm', { name }), message: t('users.grant-admin-detail'), confirmLabel: t('users.grant-admin'), danger: false, run: post('administrator', 'grant') },
    )
  }

  function askResetFactors() {
    ask({
      title: t('users.reset-factors-confirm', { name: label }),
      message: t('users.reset-factors-detail'),
      confirmLabel: t('users.reset-factors'),
      danger: true,
      run: post('second-factors', 'reset'),
    })
  }

  function askAccess() {
    const name = label
    ask(
      user.isDisabled
        ? { title: t('users.enable-confirm', { name }), message: t('users.enable-detail'), confirmLabel: t('users.enable'), danger: false, run: post('enable') }
        : { title: t('users.disable-confirm', { name }), message: t('users.disable-detail'), confirmLabel: t('users.disable'), danger: true, run: post('disable') },
    )
  }

  function askRevokeTokens() {
    ask({
      title: t('users.revoke-tokens-confirm', { name: label }),
      message: t('users.revoke-tokens-detail'),
      confirmLabel: t('users.revoke-tokens'),
      danger: true,
      run: async () => {
        await api.delete(apiPath('admin', 'users', user.id, 'api-tokens'))
        await onChanged()
      },
    })
  }

  function askDelete() {
    ask({
      title: t('users.delete-confirm', { name: label }),
      message: t('users.delete-detail'),
      confirmLabel: t('users.delete'),
      danger: true,
      run: async () => {
        await api.delete(apiPath('admin', 'users', user.id))
        await onDeleted()
      },
    })
  }

  async function issueResetLink() {
    await sensitive.run(async () => {
      resetLink = await api.post<IssuedAccountLink>(apiPath('admin', 'users', user.id, 'reset-link'))
    })
  }

  async function saveLimits() {
    const bytes = limitFromFields(amount, unit)
    const requests = parseRequestLimit(permits)
    amountError = bytes === undefined ? t('users.limit-invalid') : ''
    permitsError = requests === undefined ? t('users.request-limit-invalid') : ''
    if (bytes === undefined || requests === undefined) {
      return
    }

    const saved = await acting.run(async () => {
      if (bytes !== user.quotaBytes) {
        await api.put(apiPath('admin', 'users', user.id, 'quota'), { bytes })
      }

      if (requests !== user.requestLimit) {
        await api.put(apiPath('admin', 'users', user.id, 'request-limit'), { permits: requests })
      }

      await onChanged()
    })
    if (saved) {
      fillLimits()
      limitsSaved = true
    }
  }
</script>

<dialog bind:this={dialog} class="drawer" aria-labelledby="{id}-title" onclose={onClose}>
  <!-- The dimmed page beside the panel closes it on a click. The keyboard has Escape and the close button. -->
  <div class="scrim" role="presentation" onclick={onClose}></div>
  <div class="panel">
    <header>
      <div class="identity">
        <h2 id="{id}-title">{user.displayName}</h2>
        <p class="muted">
          {#if user.isServiceAccount}{t('users.service-badge')}{:else}{user.userName}{#if user.isAdministrator} · {t('users.administrator')}{/if}{/if}
        </p>
      </div>
      <button type="button" class="icon" bind:this={closeButton} onclick={onClose} aria-label={t('users.close-panel')} title={t('users.close-panel')}>
        <X size={18} strokeWidth={1.5} aria-hidden="true" />
      </button>
    </header>

    <dl class="summary">
      <div><dt>{t('users.column.status')}</dt><dd>{userStatus(user)}</dd></div>
      <div><dt>{t('users.column.storage')}</dt><dd>{usageText(user.usedBytes, user.limitBytes)}</dd></div>
    </dl>

    <ErrorText message={acting.error} />

    {#if parts.role}
      <section aria-labelledby="{id}-account">
        <h3 id="{id}-account">{t('users.section.account')}</h3>
        <div class="row">
          <div>
            <p class="name">{t('users.role')}</p>
            <p class="muted">{user.isAdministrator ? t('users.role.administrator') : t('users.role.user')}</p>
          </div>
          <button type="button" class="secondary" disabled={acting.busy} onclick={askRole}>
            {user.isAdministrator ? t('users.revoke-admin') : t('users.grant-admin')}
          </button>
        </div>
        <div class="row">
          <div>
            <p class="name">{t('users.password')}</p>
            <p class="muted">{t('users.reset-link-detail')}</p>
          </div>
          <button type="button" class="secondary" disabled={acting.busy} onclick={issueResetLink}>{t('users.reset-link')}</button>
        </div>
        {#if resetLink}
          <LinkBox label={t('users.reset-link-label', { name: user.userName })} url={accountLinkUrl(location.origin, resetLink.token)} expiresAt={resetLink.expiresAt} />
        {/if}
      </section>
    {/if}

    {#if parts.limits}
      <section aria-labelledby="{id}-limits">
        <h3 id="{id}-limits">{t('users.section.limits')}</h3>
        <form class="limits" novalidate onsubmit={onSubmit(saveLimits)} oninput={() => (limitsSaved = false)}>
          <div class="field">
            <label for="{id}-amount">{t('users.storage-limit')}</label>
            <div class="size">
              <input
                id="{id}-amount"
                bind:value={amount}
                inputmode="decimal"
                autocomplete="off"
                aria-invalid={amountError !== ''}
                aria-describedby="{id}-amount-hint {id}-amount-error"
              />
              <select bind:value={unit} aria-label={t('users.limit-unit')}>
                {#each limitUnits as option (option)}<option value={option}>{option}</option>{/each}
              </select>
            </div>
            <p class="hint" id="{id}-amount-hint">{storageHint}</p>
            {#if amountError}<p class="field-error" id="{id}-amount-error">{amountError}</p>{/if}
          </div>
          <div class="field">
            <label for="{id}-permits">{t('users.request-limit')}</label>
            <input
              id="{id}-permits"
              bind:value={permits}
              inputmode="numeric"
              autocomplete="off"
              aria-invalid={permitsError !== ''}
              aria-describedby="{id}-permits-hint {id}-permits-error"
            />
            <p class="hint" id="{id}-permits-hint">{requestHint}</p>
            {#if permitsError}<p class="field-error" id="{id}-permits-error">{permitsError}</p>{/if}
          </div>
          <div class="actions">
            <button disabled={acting.busy}>{t('users.save-limits')}</button>
            <span class="muted" role="status">{limitsSaved ? t('users.limits-saved') : ''}</span>
          </div>
        </form>
      </section>
    {/if}

    {#if parts.secondFactors}
      <section aria-labelledby="{id}-security">
        <h3 id="{id}-security">{t('users.section.security')}</h3>
        <div class="row">
          <div>
            <p class="name">{t('users.column.second-factors')}</p>
            <p class="muted">{secondFactors(user)}</p>
          </div>
          {#if hasSecondFactors(user)}
            <button type="button" class="danger" disabled={acting.busy} onclick={askResetFactors}>{t('users.reset-factors')}</button>
          {/if}
        </div>
      </section>
    {/if}

    <section aria-labelledby="{id}-tokens">
      <h3 id="{id}-tokens">{t('users.section.api-tokens')}</h3>
      <div class="row">
        <div>
          <p class="name" data-testid="api-token-count">{apiTokensText(user)}</p>
          {#if parts.serviceTokens}<p class="muted">{t('users.service-tokens-detail')}</p>{/if}
        </div>
        {#if user.apiTokenCount > 0}
          <button type="button" class="danger" disabled={acting.busy} onclick={askRevokeTokens}>{t('users.revoke-tokens')}</button>
        {/if}
      </div>
      {#if parts.serviceTokens}
        <ServiceAccountTokens {api} accountId={user.id} tokenCount={user.apiTokenCount} {onChanged} />
      {/if}
    </section>

    <section class="danger-zone" aria-labelledby="{id}-danger">
      <h3 id="{id}-danger">{t('users.section.danger')}</h3>
      <div class="row">
        <div>
          <p class="name">{user.isDisabled ? t('users.enable') : t('users.disable')}</p>
          <p class="muted">{user.isDisabled ? t('users.enable-detail') : t('users.disable-detail')}</p>
        </div>
        <button type="button" class={user.isDisabled ? 'secondary' : 'danger'} disabled={acting.busy} onclick={askAccess}>
          {user.isDisabled ? t('users.enable') : t('users.disable')}
        </button>
      </div>
      <div class="row">
        <div>
          <p class="name">{t('users.delete')}</p>
          <p class="muted">{t('users.delete-detail')}</p>
        </div>
        <button type="button" class="danger" disabled={acting.busy} onclick={askDelete}>{t('users.delete')}</button>
      </div>
    </section>
  </div>
</dialog>

{#if question}
  <ConfirmDialog
    title={question.title}
    message={question.message}
    confirmLabel={question.confirmLabel}
    danger={question.danger}
    busy={acting.busy}
    onConfirm={answer}
    onCancel={() => (question = null)}
  />
{/if}

{#if sensitive.waiting}
  <ReauthenticationDialog {api} onConfirmed={() => sensitive.confirmed()} onCancel={() => sensitive.cancel()} />
{/if}

<style>
  .drawer {
    width: 100vw;
    max-width: none;
    height: 100dvh;
    max-height: none;
    margin: 0;
    padding: 0;
    border: none;
    overflow: hidden;
    background: transparent;
    color: var(--text);
  }

  .drawer[open] {
    display: flex;
  }

  .drawer::backdrop {
    background: rgb(12 12 13 / 32%);
  }

  .scrim {
    flex: 1;
  }

  .panel {
    box-sizing: border-box;
    width: min(480px, 100vw);
    height: 100%;
    overflow-y: auto;
    padding: 20px 24px 32px;
    border-left: 1px solid var(--border);
    background: var(--surface);
  }

  header {
    display: flex;
    align-items: flex-start;
    gap: 12px;
    margin-bottom: 16px;
  }

  .identity {
    flex: 1;
    min-width: 0;
  }

  .identity h2 {
    margin: 0;
    overflow-wrap: anywhere;
  }

  .identity p {
    margin: 0;
    font-size: 14px;
  }

  .summary {
    display: grid;
    grid-template-columns: 1fr 1fr;
    gap: 12px;
    margin: 0 0 8px;
    padding: 12px 16px;
    border-radius: var(--radius-control);
    background: var(--sunken);
    font-size: 14px;
  }

  dt {
    font-size: 13px;
    color: var(--muted);
  }

  dd {
    margin: 0;
  }

  section {
    padding: 20px 0;
    border-top: 1px solid var(--border);
  }

  section:first-of-type {
    border-top: none;
  }

  h3 {
    font-size: 14px;
  }

  .row {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 16px;
    padding: 8px 0;
  }

  .row p {
    margin: 0;
    font-size: 14px;
  }

  .name {
    font-weight: 500;
  }

  .limits {
    max-width: none;
    gap: 16px;
  }

  .field {
    display: grid;
    gap: 4px;
  }

  .size {
    display: flex;
    gap: 8px;
  }

  .size input {
    flex: 1;
    min-width: 0;
  }

  .hint,
  .field-error {
    margin: 0;
    font-size: 13px;
  }

  .hint {
    color: var(--muted);
  }

  .field-error {
    color: var(--danger);
  }

  input[aria-invalid='true'] {
    border-color: var(--danger);
  }

  .danger-zone {
    margin-top: 8px;
    padding: 16px;
    border: 1px solid var(--danger);
    border-radius: var(--radius-card);
  }

  .danger-zone h3 {
    color: var(--danger);
  }

  @media (max-width: 40rem) {
    .scrim {
      display: none;
    }

    .panel {
      width: 100vw;
      padding: 16px;
      border-left: none;
    }

    .row {
      flex-direction: column;
      align-items: stretch;
    }
  }
</style>
