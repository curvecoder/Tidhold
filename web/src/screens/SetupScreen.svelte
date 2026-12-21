<script lang="ts">
  import type { ApiClient } from '../lib/api'
  import { onSubmit } from '../lib/forms'
  import { t } from '../lib/i18n.svelte'
  import { Task } from '../lib/task.svelte'
  import ErrorText from '../components/ErrorText.svelte'

  let { api, onDone }: { api: ApiClient; onDone: () => Promise<void> } = $props()

  let setupCode = $state('')
  let userName = $state('')
  let displayName = $state('')
  let password = $state('')
  const task = new Task()

  async function submit() {
    if (await task.run(() => api.post('/api/setup', { setupCode: setupCode.trim(), userName, displayName, password }))) {
      await onDone()
    }
  }
</script>

<section class="card">
  <h2>{t('setup.title')}</h2>
  <p>
    {t('setup.intro-before')} <code>setup-code</code> {t('setup.intro-after')}
  </p>
  <form onsubmit={onSubmit(submit)}>
    <label>{t('setup.code')} <input bind:value={setupCode} required autocomplete="off" /></label>
    <label>{t('setup.user-name')} <input bind:value={userName} required autocomplete="username" /></label>
    <label>{t('setup.display-name')} <input bind:value={displayName} required autocomplete="name" /></label>
    <label>{t('setup.password')} <input type="password" bind:value={password} required autocomplete="new-password" /></label>
    <ErrorText message={task.error} />
    <div class="actions"><button disabled={task.busy}>{t('setup.create')}</button></div>
  </form>
</section>
