<script lang="ts">
  import type { ApiClient } from '../lib/api'
  import { onSubmit } from '../lib/forms'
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
  <h2>Set up Tidhold</h2>
  <p>
    Create the first administrator account. The setup code is written in the server log and in the <code>setup-code</code> file of
    the data folder.
  </p>
  <form onsubmit={onSubmit(submit)}>
    <label>Setup code <input bind:value={setupCode} required autocomplete="off" /></label>
    <label>User name <input bind:value={userName} required autocomplete="username" /></label>
    <label>Display name <input bind:value={displayName} required autocomplete="name" /></label>
    <label>Password <input type="password" bind:value={password} required autocomplete="new-password" /></label>
    <ErrorText message={task.error} />
    <div class="actions"><button disabled={task.busy}>Create the administrator</button></div>
  </form>
</section>
