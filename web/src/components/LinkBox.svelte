<script lang="ts">
  import { formatDateTime } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'

  let { label, url, expiresAt }: { label: string; url: string; expiresAt: string } = $props()
  let copied = $state(false)

  async function copy() {
    await navigator.clipboard.writeText(url)
    copied = true
  }
</script>

<div class="link-box">
  <label>
    {label}
    <input readonly value={url} />
  </label>
  <div class="actions">
    <button type="button" class="secondary" onclick={copy}>{copied ? t('link-box.copied') : t('link-box.copy')}</button>
    <span class="muted">{t('link-box.valid-until', { date: formatDateTime(expiresAt) })}</span>
  </div>
</div>

<style>
  .link-box {
    display: grid;
    gap: 0.5rem;
    margin-top: 0.75rem;
  }
</style>
