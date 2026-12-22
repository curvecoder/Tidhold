<script lang="ts">
  import type { ApiClient } from '../lib/api'
  import { onSubmit } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'
  import { PendingQuestion } from '../lib/questions.svelte'
  import QuestionDialog from './QuestionDialog.svelte'

  let { api, onSessionChanged }: { api: ApiClient; onSessionChanged: () => Promise<void> } = $props()

  let currentPassword = $state('')
  let newPassword = $state('')
  let confirmation = $state('')
  let saved = $state(false)
  const task = new Task()
  const everywhere = new Task()

  async function submit() {
    saved = false
    if (newPassword !== confirmation) {
      task.error = t('password.mismatch')
      return
    }

    if (await task.run(() => api.post('/api/account/password', { currentPassword, newPassword }))) {
      currentPassword = newPassword = confirmation = ''
      saved = true
      await onSessionChanged()
    }
  }

  const questions = new PendingQuestion()

  function signOutEverywhere() {
    questions.ask({
      title: t('password.sign-out-confirm'),
      message: t('password.sign-out-detail'),
      confirmLabel: t('password.sign-out-everywhere'),
      danger: true,
      run: async () => {
        if (await everywhere.run(() => api.post('/api/account/sign-out-everywhere'))) {
          await onSessionChanged()
        }
      },
    })
  }
</script>

<section class="card">
  <h3>{t('password.title')}</h3>
  <form onsubmit={onSubmit(submit)}>
    <label>{t('password.current')} <input type="password" bind:value={currentPassword} required autocomplete="current-password" /></label>
    <label>{t('password.new')} <input type="password" bind:value={newPassword} required autocomplete="new-password" /></label>
    <label>{t('password.repeat')} <input type="password" bind:value={confirmation} required autocomplete="new-password" /></label>
    <ErrorText message={task.error} />
    {#if saved}
      <p role="status">{t('password.changed')}</p>
    {/if}
    <div class="actions"><button disabled={task.busy}>{t('password.change')}</button></div>
  </form>
  <h3 class="spaced">{t('password.sessions')}</h3>
  <ErrorText message={everywhere.error} />
  <button type="button" class="danger" disabled={everywhere.busy} onclick={signOutEverywhere}>{t('password.sign-out-everywhere')}</button>
</section>

<QuestionDialog pending={questions} />

<style>
  .spaced {
    margin-top: 1.5rem;
  }
</style>
