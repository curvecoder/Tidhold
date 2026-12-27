<script lang="ts">
  import { formatDateTime } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import CopyButton from './CopyButton.svelte'

  let { label, url, expiresAt }: { label: string; url: string; expiresAt: string } = $props()
</script>

<div class="link-box">
  <label>
    {label}
    <input readonly value={url} />
  </label>
  <div class="actions">
    <CopyButton text={url} />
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
