<script lang="ts">
  import { onMount } from 'svelte'
  import { apiPath, type ApiClient } from '../lib/api'
  import type { SettingView } from '../lib/contracts'
  import { filterSettings, groupSettings, nameOf } from '../lib/settings'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'

  let { api }: { api: ApiClient } = $props()

  let settings = $state<SettingView[]>([])
  let drafts = $state<Record<string, string>>({})
  let query = $state('')
  let restarting = $state(false)
  const loading = new Task()
  const acting = new Task()

  const groups = $derived(groupSettings(filterSettings(settings, query)))
  const waiting = $derived(settings.some((setting) => setting.waitsForRestart))

  const sourceText: Record<string, string> = {
    default: 'Default',
    configuration: 'Settings file',
    administration: 'Changed here',
  }

  async function load() {
    settings = await api.get<SettingView[]>('/api/admin/settings')
    drafts = Object.fromEntries(settings.map((setting) => [setting.key, setting.isSecret ? '' : (setting.value ?? '')]))
  }

  function changed(setting: SettingView): boolean {
    return setting.isSecret ? drafts[setting.key] !== '' : drafts[setting.key] !== (setting.value ?? '')
  }

  async function save(setting: SettingView) {
    await acting.run(async () => {
      await api.put(apiPath('admin', 'settings', setting.key), { value: drafts[setting.key] })
      await load()
    })
  }

  async function reset(setting: SettingView) {
    if (confirm(`Return ${setting.key} to the value of the settings file?`)) {
      await acting.run(async () => {
        await api.delete(apiPath('admin', 'settings', setting.key))
        await load()
      })
    }
  }

  async function restart() {
    if (confirm('Restart the server now? Uploads and downloads in progress are cut; the server is back in a few seconds.')) {
      await acting.run(async () => {
        await api.post('/api/admin/restart')
        restarting = true
      })
    }
  }

  onMount(() => {
    void loading.run(load)
  })
</script>

<section class="card">
  <h3>Settings</h3>
  <p class="muted">
    A value changed here wins over the settings file. Settings that decide who reaches the server, where data lives and which programs run
    can only be changed in the settings file.
  </p>
  <ErrorText message={loading.error || acting.error} />
  {#if restarting}
    <p role="status">The server is restarting. Reload the page in a few seconds.</p>
  {:else if waiting}
    <p role="status" class="restart">
      Some changes apply after a restart.
      <button type="button" disabled={acting.busy} onclick={restart}>Restart the server</button>
    </p>
  {/if}
  <label class="search">
    Filter
    <input type="search" bind:value={query} placeholder="Name or value" />
  </label>

  {#each groups as group (group.section)}
    <h4>{group.section}</h4>
    <table aria-label={`Settings ${group.section}`}>
      <tbody>
        {#each group.settings as setting (setting.key)}
          <tr data-key={setting.key}>
            <th scope="row">
              {nameOf(setting.key)}
              <span class="muted">
                {sourceText[setting.source] ?? setting.source}{#if !setting.isSecret && setting.defaultValue !== null && setting.source !== 'default'}
                  · default {setting.defaultValue}{/if}{#if !setting.appliesAtOnce} · after a restart{/if}{#if setting.waitsForRestart} · waiting for a restart{/if}
              </span>
            </th>
            <td>
              {#if setting.locked}
                <span class="value">{setting.isSecret ? (setting.isSet ? 'Set' : 'Not set') : setting.value || '(empty)'}</span>
              {:else if setting.kind === 'boolean'}
                <select aria-label={setting.key} bind:value={drafts[setting.key]}>
                  <option value="true">Yes</option>
                  <option value="false">No</option>
                </select>
              {:else if setting.kind === 'choice'}
                <select aria-label={setting.key} bind:value={drafts[setting.key]}>
                  {#each setting.choices as choice (choice)}<option value={choice}>{choice}</option>{/each}
                </select>
              {:else if setting.kind === 'list'}
                <textarea aria-label={setting.key} rows="3" bind:value={drafts[setting.key]} placeholder="One entry per line"></textarea>
              {:else if setting.isSecret}
                <input aria-label={setting.key} type="password" autocomplete="new-password" bind:value={drafts[setting.key]} placeholder={setting.isSet ? 'Set: type to replace' : 'Not set'} />
              {:else}
                <input aria-label={setting.key} inputmode={setting.kind === 'number' ? 'numeric' : undefined} bind:value={drafts[setting.key]} />
              {/if}
            </td>
            <td class="actions">
              {#if setting.locked}
                <span class="muted">Settings file only</span>
              {:else}
                <button type="button" disabled={acting.busy || !changed(setting)} onclick={() => save(setting)}>Save</button>
                {#if setting.source === 'administration'}
                  <button type="button" class="secondary" disabled={acting.busy} onclick={() => reset(setting)}>Reset</button>
                {/if}
              {/if}
            </td>
          </tr>
        {/each}
      </tbody>
    </table>
  {/each}
</section>

<style>
  h4 {
    margin: 24px 0 8px;
  }

  th {
    width: 40%;
    font-weight: 500;
    text-align: start;
    vertical-align: top;
  }

  th .muted {
    display: block;
    font-weight: 400;
    font-size: 12px;
  }

  td input,
  td select,
  td textarea {
    width: 100%;
  }

  .value {
    font-family: var(--mono, monospace);
    font-size: 13px;
    overflow-wrap: anywhere;
  }

  .search {
    display: flex;
    gap: 8px;
    align-items: center;
    margin: 16px 0;
  }

  .restart {
    display: flex;
    gap: 12px;
    align-items: center;
  }
</style>
