<script lang="ts">
  import type { ApiClient } from '../lib/api'
  import { defaultLifetimeDays, parseNetworks, scopeLabelKey, withScope } from '../lib/apitokens'
  import type { CreatedApiToken } from '../lib/contracts'
  import { onSubmit } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'

  type Props = {
    api: ApiClient
    /** Where the token is created. */
    path: string
    /** The rights the form offers. */
    offered: string[]
    /** True when the person types their password again, as for their own tokens. A service account's token has none to type. */
    withPassword: boolean
    onCreated: (created: CreatedApiToken) => Promise<void>
  }

  let { api, path, offered, withPassword, onCreated }: Props = $props()

  const id = $props.id()
  let name = $state('')
  let scopes = $state<string[]>([])
  let lifetime = $state<number | null>(defaultLifetimeDays)
  let networks = $state('')
  let currentPassword = $state('')
  const creating = new Task()

  async function create() {
    const outcome: { token?: CreatedApiToken } = {}
    const request = async () => {
      const body = { name, scopes, expiresInDays: lifetime, networks: parseNetworks(networks) }
      outcome.token = await api.post<CreatedApiToken>(path, withPassword ? { ...body, currentPassword } : body)
    }
    if (await creating.run(request)) {
      name = networks = currentPassword = ''
      scopes = []
      lifetime = defaultLifetimeDays
      if (outcome.token !== undefined) {
        await onCreated(outcome.token)
      }
    }
  }
</script>

<form onsubmit={onSubmit(create)}>
  <label>{t('api-tokens.name')} <input bind:value={name} required maxlength="100" autocomplete="off" placeholder={t('api-tokens.name-example')} /></label>
  <fieldset>
    <legend>{t('api-tokens.rights-legend')}</legend>
    {#each offered as scope (scope)}
      <label class="check">
        <input type="checkbox" checked={scopes.includes(scope)} onchange={(event) => (scopes = withScope(scopes, scope, event.currentTarget.checked))} />
        <span><code>{scope}</code> <span class="muted">{t(scopeLabelKey(scope))}</span></span>
      </label>
    {/each}
  </fieldset>
  <label>{t('api-tokens.lifetime')} <input type="number" bind:value={lifetime} required min="1" step="1" inputmode="numeric" /></label>
  <label>
    {t('api-tokens.networks-label')}
    <textarea bind:value={networks} rows="3" spellcheck="false" autocomplete="off" aria-describedby="{id}-networks"></textarea>
  </label>
  <p class="hint muted" id="{id}-networks">{t('api-tokens.networks-hint')}</p>
  {#if withPassword}
    <label>{t('password.current')} <input type="password" bind:value={currentPassword} required autocomplete="current-password" /></label>
  {/if}
  <ErrorText message={creating.error} />
  <div class="actions"><button disabled={creating.busy}>{t('api-tokens.create')}</button></div>
</form>

<style>
  fieldset {
    display: grid;
    gap: 6px;
    margin: 0;
    padding: 8px 12px;
    border: 1px solid var(--border);
    border-radius: var(--radius-control);
  }

  legend {
    padding: 0 4px;
    font-size: 14px;
    font-weight: 500;
    color: var(--secondary);
  }

  label.check {
    align-items: flex-start;
  }

  .hint {
    margin: -4px 0 0;
    font-size: 13px;
  }

  textarea {
    font-family: ui-monospace, monospace;
  }
</style>
