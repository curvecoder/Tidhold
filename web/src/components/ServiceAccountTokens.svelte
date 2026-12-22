<script lang="ts">
  import { untrack } from 'svelte'
  import { apiPath, type ApiClient } from '../lib/api'
  import { newestFirst, serviceScopes } from '../lib/apitokens'
  import type { ApiToken, CreatedApiToken } from '../lib/contracts'
  import { Task } from '../lib/task.svelte'
  import ApiTokenCreated from './ApiTokenCreated.svelte'
  import ApiTokenForm from './ApiTokenForm.svelte'
  import ApiTokenList from './ApiTokenList.svelte'
  import ErrorText from './ErrorText.svelte'

  let {
    api,
    accountId,
    tokenCount,
    onChanged,
  }: { api: ApiClient; accountId: string; tokenCount: number; onChanged: () => Promise<void> } = $props()

  const path = $derived(apiPath('admin', 'users', accountId, 'api-tokens'))
  let tokens = $state<ApiToken[]>([])
  let created = $state<CreatedApiToken | null>(null)
  const loading = new Task()

  async function load() {
    await loading.run(async () => {
      tokens = newestFirst(await api.get<ApiToken[]>(path))
      // The token shown once goes away with its revocation, including a revocation of all the tokens from the panel.
      if (created !== null && !tokens.some((token) => token.id === created?.id)) {
        created = null
      }
    })
  }

  async function made(token: CreatedApiToken) {
    created = token
    await onChanged()
  }

  async function revoke(token: ApiToken) {
    await api.delete(apiPath('admin', 'users', accountId, 'api-tokens', token.id))
    await onChanged()
  }

  // The count lives in the list of accounts, which the panel follows: a change there means the tokens changed, whoever changed them.
  $effect(() => {
    void tokenCount
    untrack(() => void load())
  })
</script>

<ErrorText message={loading.error} />
<ApiTokenList {tokens} busy={loading.busy} {revoke} />
{#if created}
  <ApiTokenCreated {created} />
{/if}
<ApiTokenForm {api} {path} offered={[...serviceScopes]} withPassword={false} onCreated={made} />
