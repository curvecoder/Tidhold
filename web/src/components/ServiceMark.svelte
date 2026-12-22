<script lang="ts">
  import { t } from '../lib/i18n.svelte'
</script>

<span class="service">{t('chat.service')}</span>

<style>
  .service {
    margin-left: 6px;
    padding: 0 6px;
    font-size: 12px;
    line-height: 18px;
    color: var(--secondary);
    border: 1px solid var(--border-strong);
    border-radius: 4px;
    white-space: nowrap;
  }
</style>
