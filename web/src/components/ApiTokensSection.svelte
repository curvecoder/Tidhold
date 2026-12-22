<script lang="ts">
  import { onMount } from 'svelte'
  import { apiPath, type ApiClient } from '../lib/api'
  import { newestFirst, offeredScopes } from '../lib/apitokens'
  import type { ApiToken, CreatedApiToken } from '../lib/contracts'
  import { t } from '../lib/i18n.svelte'
  import { Task } from '../lib/task.svelte'
  import ApiTokenCreated from './ApiTokenCreated.svelte'
  import ApiTokenForm from './ApiTokenForm.svelte'
  import ApiTokenList from './ApiTokenList.svelte'
  import ErrorText from './ErrorText.svelte'

  let { api, isAdministrator }: { api: ApiClient; isAdministrator: boolean } = $props()

  const path = apiPath('account', 'api-tokens')
  let tokens = $state<ApiToken[]>([])
  let created = $state<CreatedApiToken | null>(null)
  const loading = new Task()

  async function load() {
    await loading.run(async () => {
      tokens = newestFirst(await api.get<ApiToken[]>(path))
    })
  }

  async function made(token: CreatedApiToken) {
    created = token
    await load()
  }

  async function revoke(token: ApiToken) {
    await api.delete(apiPath('account', 'api-tokens', token.id))
    if (created?.id === token.id) {
      created = null
    }

    await load()
  }

  onMount(() => {
    void load()
  })
</script>

<section class="card" data-testid="api-tokens">
  <h3>{t('api-tokens.title')}</h3>
  <p class="muted">{t('api-tokens.explanation')}</p>
  <ErrorText message={loading.error} />
  <ApiTokenList {tokens} busy={loading.busy} {revoke} />
  {#if created}
    <ApiTokenCreated {created} />
  {/if}
  <ApiTokenForm {api} {path} offered={offeredScopes(isAdministrator)} withPassword onCreated={made} />
</section>
