<script lang="ts">
  import { onMount } from 'svelte'
  import type { ApiClient } from '../lib/api'
  import type { LockdownView } from '../lib/contracts'
  import { formatDateTime } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { needsReauthentication } from '../lib/settings'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'
  import ReauthenticationDialog from './ReauthenticationDialog.svelte'

  let { api }: { api: ApiClient } = $props()

  let lockdown = $state<LockdownView | null>(null)
  // Lifting the lockdown asks for the password and second factor again, as a sensitive setting does (ADR 0040).
  let waitingForPassword = $state(false)
  const task = new Task()

  async function load() {
    lockdown = await api.get<LockdownView>('/api/admin/lockdown')
  }

  async function lift() {
    await task.run(async () => {
      try {
        await api.delete('/api/admin/lockdown')
        await load()
      } catch (error) {
        if (!needsReauthentication(error)) {
          throw error
        }

        waitingForPassword = true
      }
    })
  }

  async function reauthenticated() {
    waitingForPassword = false
    await lift()
  }

  onMount(() => {
    void task.run(load)
  })
</script>

{#if lockdown?.active}
  <section class="lockdown" role="alert">
    <h3>{t('lockdown.title')}</h3>
    <p>{t('lockdown.since', { date: formatDateTime(lockdown.startedAt ?? '') })}</p>
    <p>{t('lockdown.advice')}</p>
    <ErrorText message={task.error} />
    <div class="actions">
      <button type="button" class="danger" disabled={task.busy} onclick={lift}>{task.busy ? t('lockdown.lifting') : t('lockdown.lift')}</button>
    </div>
  </section>
{:else}
  <ErrorText message={task.error} />
{/if}

{#if waitingForPassword}
  <ReauthenticationDialog {api} onConfirmed={reauthenticated} onCancel={() => (waitingForPassword = false)} />
{/if}

<style>
  .lockdown {
    margin-bottom: 20px;
    padding: 16px 20px;
    border: 1px solid var(--danger);
    border-radius: 8px;
    background: var(--danger-soft);
  }

  .lockdown h3 {
    margin-top: 0;
    color: var(--danger);
  }
</style>
