<script lang="ts">
  import { onMount } from 'svelte'
  import { apiPath, type ApiClient } from '../lib/api'
  import type { SettingView } from '../lib/contracts'
  import { t } from '../lib/i18n.svelte'
  import { descriptionKey, fileOnlyKey, filterSettings, groupSettings, nameOf, needsReauthentication } from '../lib/settings'
  import { Task } from '../lib/task.svelte'
  import ErrorText from './ErrorText.svelte'
  import ReauthenticationDialog from './ReauthenticationDialog.svelte'
  import LockKeyhole from '@lucide/svelte/icons/lock-keyhole'
  import { PendingQuestion } from '../lib/questions.svelte'
  import QuestionDialog from './QuestionDialog.svelte'

  let { api }: { api: ApiClient } = $props()

  let settings = $state<SettingView[]>([])
  let drafts = $state<Record<string, string>>({})
  let query = $state('')
  let restarting = $state(false)
  // The change waiting for the password and second factor, sent again once they are typed (ADR 0037).
  let waitingForPassword = $state<(() => Promise<void>) | null>(null)
  const loading = new Task()
  const acting = new Task()

  const groups = $derived(groupSettings(filterSettings(settings, query, (key) => t(descriptionKey(key)))))
  const waiting = $derived(settings.some((setting) => setting.waitsForRestart))

  const sourceText: Record<string, string> = {
    default: 'settings.source.default',
    configuration: 'settings.source.configuration',
    administration: 'settings.source.administration',
  }

  /** Where the value comes from, its default and when it applies, each part led by its own separator. */
  function details(setting: SettingView): string {
    const parts = [sourceText[setting.source] ? t(sourceText[setting.source]) : setting.source]
    if (!setting.isSecret && setting.defaultValue !== null && setting.source !== 'default') {
      parts.push(t('settings.default-value', { value: setting.defaultValue || t('settings.empty') }))
    }

    if (!setting.appliesAtOnce) {
      parts.push(t('settings.after-restart'))
    }

    if (setting.waitsForRestart) {
      parts.push(t('settings.waiting-restart'))
    }

    return parts.join(' ')
  }

  async function load() {
    settings = await api.get<SettingView[]>('/api/admin/settings')
    drafts = Object.fromEntries(settings.map((setting) => [setting.key, setting.isSecret ? '' : (setting.value ?? '')]))
  }

  function changed(setting: SettingView): boolean {
    return setting.isSecret ? drafts[setting.key] !== '' : drafts[setting.key] !== (setting.value ?? '')
  }

  /** Runs a change, and keeps it for the dialog when the server first wants the password and second factor again. */
  async function change(work: () => Promise<void>) {
    await acting.run(async () => {
      try {
        await work()
      } catch (error) {
        if (!needsReauthentication(error)) {
          throw error
        }

        waitingForPassword = work
      }
    })
  }

  async function reauthenticated() {
    const work = waitingForPassword
    waitingForPassword = null
    if (work !== null) {
      await change(work)
    }
  }

  async function save(setting: SettingView) {
    await change(async () => {
      await api.put(apiPath('admin', 'settings', setting.key), { value: drafts[setting.key] })
      await load()
    })
  }

  const questions = new PendingQuestion()

  function reset(setting: SettingView) {
    questions.ask({
      title: t('settings.reset-confirm', { key: setting.key }),
      message: t('settings.reset-detail'),
      confirmLabel: t('settings.reset'),
      danger: false,
      run: () =>
        change(async () => {
          await api.delete(apiPath('admin', 'settings', setting.key))
          await load()
        }),
    })
  }

  function restart() {
    questions.ask({
      title: t('settings.restart-confirm'),
      message: t('settings.restart-detail'),
      confirmLabel: t('settings.restart'),
      danger: true,
      run: () =>
        acting.run(async () => {
          await api.post('/api/admin/restart')
          restarting = true
        }),
    })
  }

  onMount(() => {
    void loading.run(load)
  })
</script>

<section class="card">
  <h3>{t('settings.title')}</h3>
  <p class="muted">
    {t('settings.intro')}
  </p>
  <ErrorText message={loading.error || acting.error} />
  {#if restarting}
    <p role="status">{t('settings.restarting')}</p>
  {:else if waiting}
    <p role="status" class="restart">
      {t('settings.changes-after-restart')}
      <button type="button" disabled={acting.busy} onclick={restart}>{t('settings.restart')}</button>
    </p>
  {/if}
  <label class="search">
    {t('settings.filter')}
    <input type="search" bind:value={query} placeholder={t('settings.filter-placeholder')} />
  </label>

  {#each groups as group (group.section)}
    <h4>{group.section}</h4>
    <table aria-label={t('settings.group-label', { section: group.section })}>
      <colgroup><col class="name" /><col /><col class="side" /></colgroup>
      <tbody>
        {#each group.settings as setting (setting.key)}
          <tr data-key={setting.key}>
            <th scope="row">
              <span class="name">
                {nameOf(setting.key)}
                {#if setting.sensitive}
                  <span class="sensitive"><LockKeyhole size={13} aria-hidden="true" />{t('settings.sensitive')}</span>
                {/if}
              </span>
              <span class="description">{t(descriptionKey(setting.key))}</span>
              <span class="muted">{details(setting)}</span>
            </th>
            <td>
              {#if setting.locked}
                <span class="value">{setting.isSecret ? (setting.isSet ? t('settings.set') : t('settings.not-set')) : setting.value || t('settings.empty')}</span>
              {:else if setting.kind === 'boolean'}
                <select aria-label={setting.key} bind:value={drafts[setting.key]}>
                  <option value="true">{t('settings.yes')}</option>
                  <option value="false">{t('settings.no')}</option>
                </select>
              {:else if setting.kind === 'choice'}
                <select aria-label={setting.key} bind:value={drafts[setting.key]}>
                  {#each setting.choices as choice (choice)}<option value={choice}>{choice}</option>{/each}
                </select>
              {:else if setting.kind === 'list'}
                <textarea aria-label={setting.key} rows="3" bind:value={drafts[setting.key]} placeholder={t('settings.list-placeholder')}></textarea>
              {:else if setting.isSecret}
                <input aria-label={setting.key} type="password" autocomplete="new-password" bind:value={drafts[setting.key]} placeholder={setting.isSet ? t('settings.secret-set-placeholder') : t('settings.not-set')} />
              {:else}
                <input aria-label={setting.key} inputmode={setting.kind === 'number' ? 'numeric' : undefined} bind:value={drafts[setting.key]} />
              {/if}
            </td>
            <td>
              {#if setting.locked}
                <span class="muted">{t(fileOnlyKey(setting.lockReason))}</span>
              {:else}
                <!-- The flex box stays inside the cell: a cell shown as flex leaves the table row and its borders. -->
                <div class="actions">
                  <button type="button" disabled={acting.busy || !changed(setting)} onclick={() => save(setting)}>{t('settings.save')}</button>
                  {#if setting.source === 'administration'}
                    <button type="button" class="secondary" disabled={acting.busy} onclick={() => reset(setting)}>{t('settings.reset')}</button>
                  {/if}
                </div>
              {/if}
            </td>
          </tr>
        {/each}
      </tbody>
    </table>
  {/each}
</section>

{#if waitingForPassword !== null}
  <ReauthenticationDialog {api} onConfirmed={reauthenticated} onCancel={() => (waitingForPassword = null)} />
{/if}

<QuestionDialog pending={questions} />

<style>
  h4 {
    margin: 24px 0 8px;
  }

  /* A fixed layout gives every section the same columns, so the cells line up from one table to the next. */
  table {
    table-layout: fixed;
  }

  col.name {
    width: 40%;
  }

  col.side {
    width: 11rem;
  }

  th,
  td {
    vertical-align: top;
    overflow-wrap: anywhere;
  }

  th {
    font-weight: 500;
    text-align: start;
  }

  /* The global rule removes the last line of the value cells only: the name cell follows it. */
  tbody tr:last-child th {
    border-bottom: none;
  }

  th .muted,
  th .description {
    display: block;
    font-weight: 400;
    font-size: 12px;
  }

  th .description {
    margin-top: 2px;
    color: var(--secondary);
  }

  .sensitive {
    display: inline-flex;
    gap: 4px;
    align-items: center;
    margin-left: 6px;
    color: var(--accent);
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

  @media (max-width: 40rem) {
    col.name {
      width: 35%;
    }

    col.side {
      width: 6rem;
    }
  }

  .restart {
    display: flex;
    gap: 12px;
    align-items: center;
  }
</style>
