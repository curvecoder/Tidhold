<script lang="ts">
  import type { ApiToken } from '../lib/contracts'
  import { formatDateTime } from '../lib/forms'
  import { networksText, scopesText } from '../lib/apitokens'
  import { t } from '../lib/i18n.svelte'
  import { Task } from '../lib/task.svelte'
  import ConfirmDialog from './ConfirmDialog.svelte'
  import ErrorText from './ErrorText.svelte'

  let { tokens, busy = false, revoke }: { tokens: ApiToken[]; busy?: boolean; revoke: (token: ApiToken) => Promise<void> } = $props()

  let asking = $state<ApiToken | null>(null)
  const revoking = new Task()

  async function answer() {
    const token = asking
    if (token === null) {
      return
    }

    await revoking.run(() => revoke(token))
    asking = null
  }
</script>

{#if tokens.length > 0}
  <ul class="tokens" data-testid="api-token-list">
    {#each tokens as token (token.id)}
      <li>
        <span class="name">{token.name}</span>
        <span class="details muted">
          {t('api-tokens.rights', { rights: scopesText(token.scopes) })} ·
          {t('api-tokens.networks', { networks: networksText(token.networks) })} ·
          {t('api-tokens.expires', { date: formatDateTime(token.expiresAt) })} ·
          {token.lastUsedAt === null ? t('api-tokens.never-used') : t('api-tokens.last-used', { date: formatDateTime(token.lastUsedAt) })}
        </span>
        <button type="button" class="danger" disabled={revoking.busy} onclick={() => (asking = token)}>{t('api-tokens.revoke')}</button>
      </li>
    {/each}
  </ul>
{:else if !busy}
  <p class="muted">{t('api-tokens.none')}</p>
{/if}
<ErrorText message={revoking.error} />
{#if asking}
  <ConfirmDialog
    title={t('api-tokens.revoke-title', { name: asking.name })}
    message={t('api-tokens.revoke-detail')}
    confirmLabel={t('api-tokens.revoke')}
    danger
    busy={revoking.busy}
    onConfirm={answer}
    onCancel={() => (asking = null)}
  />
{/if}

<style>
  .tokens {
    list-style: none;
    padding: 0;
    margin: 0 0 16px;
    display: grid;
    gap: 12px;
  }

  .tokens li {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 4px 12px;
  }

  .name {
    font-weight: 500;
  }

  .details {
    flex: 1 1 16rem;
    font-size: 14px;
    overflow-wrap: anywhere;
  }

  .tokens button {
    margin-left: auto;
  }
</style>
