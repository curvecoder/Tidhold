<script lang="ts">
  import type { InstallPrompt } from '../lib/install.svelte'
  import { t } from '../lib/i18n.svelte'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'
  import Smartphone from '@lucide/svelte/icons/smartphone'

  let { install }: { install: InstallPrompt } = $props()
  const installing = new Task()
</script>

<!-- Shown only where the app can still be installed: nothing once it runs in its own window. -->
{#if install.offer !== 'none'}
  <section class="card" data-testid="install-app">
    <h3>{t('account.install.title')}</h3>
    {#if install.offer === 'install'}
      <p class="muted">{t('account.install.explanation')}</p>
      <button type="button" class="secondary" disabled={installing.busy} onclick={() => installing.run(() => install.install())}>
        <Smartphone size={16} strokeWidth={1.75} aria-hidden="true" />{t('account.install.button')}
      </button>
      <ErrorText message={installing.error} />
    {:else}
      <p class="muted">{t('account.install.apple-hint')}</p>
    {/if}
  </section>
{/if}
