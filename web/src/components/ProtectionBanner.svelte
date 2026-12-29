<script lang="ts">
  import LockOpen from '@lucide/svelte/icons/lock-open'
  import ShieldCheck from '@lucide/svelte/icons/shield-check'
  import type { ApiClient } from '../lib/api'
  import type { ProtectedFolder } from '../lib/contracts'
  import { formatDateTime } from '../lib/forms'
  import { t, tn } from '../lib/i18n.svelte'
  import { isUnlocked } from '../lib/protection'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'
  import ReauthenticationDialog from './ReauthenticationDialog.svelte'

  let { api, folder, minutes, onChanged }: { api: ApiClient; folder: ProtectedFolder; minutes: number; onChanged: () => Promise<void> } = $props()

  let asking = $state(false)
  const task = new Task()
  const address = $derived(`/api/protected-folders/${folder.id}`)
  const unlocked = $derived(isUnlocked(folder))

  async function lock() {
    await task.run(async () => {
      await api.post(`${address}/lock`, {})
      await onChanged()
    })
  }

  async function remove() {
    const removed = await task.run(async () => {
      await api.delete(address)
      await onChanged()
    })
    // Locked meanwhile: the page has to say so too.
    if (!removed) {
      await onChanged()
    }
  }

  async function confirmed() {
    asking = false
    await onChanged()
  }
</script>

<section class="protection" class:unlocked aria-label={t('protection.label')}>
  {#if unlocked}
    <LockOpen size={20} strokeWidth={1.75} aria-hidden="true" />
    <div class="text">
      <p class="title">{t('protection.unlocked', { folder: folder.path, time: formatDateTime(folder.unlockedUntil ?? '') })}</p>
      <p class="muted">{t('protection.unlocked-hint')}</p>
    </div>
    <div class="actions">
      <button type="button" disabled={task.busy} onclick={lock}>{t('protection.lock')}</button>
      <button type="button" class="secondary" disabled={task.busy} onclick={remove}>{t('protection.remove')}</button>
    </div>
  {:else}
    <ShieldCheck size={20} strokeWidth={1.75} aria-hidden="true" />
    <div class="text">
      <p class="title">{t('protection.locked', { folder: folder.path })}</p>
      <p class="muted">{t('protection.locked-hint')}</p>
    </div>
    <div class="actions">
      <button type="button" class="secondary" onclick={() => (asking = true)}>{t('protection.unlock')}</button>
    </div>
  {/if}
</section>
<ErrorText message={task.error} />

{#if asking}
  <ReauthenticationDialog
    {api}
    confirmPath="{address}/unlock"
    optionsPath="/api/protected-folders/passkey-options"
    reason={tn('protection.reason', minutes)}
    onConfirmed={confirmed}
    onCancel={() => (asking = false)}
  />
{/if}

<style>
  .protection {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 12px;
    margin-bottom: 16px;
    padding: 12px 16px;
    border: 1px solid var(--border);
    border-radius: var(--radius-card);
    background: var(--surface);
  }

  .protection > :global(svg) {
    flex: none;
    color: var(--accent);
  }

  .unlocked {
    border-color: var(--border-strong);
    background: var(--accent-soft);
  }

  .text {
    flex: 1 1 240px;
    min-width: 0;
  }

  .text p {
    margin: 0;
    overflow-wrap: anywhere;
  }

  .title {
    font-weight: 500;
  }
</style>
