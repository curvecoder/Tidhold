<script lang="ts">
  import type { CreatedApiToken } from '../lib/contracts'
  import { t } from '../lib/i18n.svelte'

  let { created }: { created: CreatedApiToken } = $props()
  let copied = $state(false)

  async function copy() {
    await navigator.clipboard.writeText(created.token)
    copied = true
  }
</script>

<div class="created" role="status">
  <p>{t('api-tokens.created', { name: created.name })}</p>
  <code class="secret" data-testid="new-api-token">{created.token}</code>
  <div class="actions">
    <button type="button" class="secondary" onclick={copy}>{copied ? t('link-box.copied') : t('link-box.copy')}</button>
  </div>
</div>

<style>
  .created {
    display: grid;
    gap: 8px;
    margin-bottom: 16px;
  }

  .created p {
    margin: 0;
  }

  .secret {
    font-size: 1.05rem;
    letter-spacing: 0.02em;
    overflow-wrap: anywhere;
  }
</style>
