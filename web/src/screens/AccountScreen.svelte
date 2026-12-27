<script lang="ts">
  import { onMount } from 'svelte'
  import type { ApiClient } from '../lib/api'
  import type { AccountProfile, AccountSecurity, MemberGroup, StorageUsage } from '../lib/contracts'
  import { usageText } from '../lib/quotas'
  import { languages, t } from '../lib/i18n.svelte'
  import { Task } from '../lib/task.svelte'
  import ApiTokensSection from '../components/ApiTokensSection.svelte'
  import AppPasswordsSection from '../components/AppPasswordsSection.svelte'
  import AuthenticatorSection from '../components/AuthenticatorSection.svelte'
  import NotificationsSection from '../components/NotificationsSection.svelte'
  import PresenceSection from '../components/PresenceSection.svelte'
  import PushSection from '../components/PushSection.svelte'
  import ErrorText from '../components/ErrorText.svelte'
  import InstallSection from '../components/InstallSection.svelte'
  import type { InstallPrompt } from '../lib/install.svelte'
  import PasskeySection from '../components/PasskeySection.svelte'
  import PasswordSection from '../components/PasswordSection.svelte'

  let {
    api,
    user,
    davOn = false,
    chatOn = false,
    calendarsOn = false,
    install,
    onSessionChanged,
  }: {
    api: ApiClient
    user: AccountProfile
    davOn?: boolean
    chatOn?: boolean
    calendarsOn?: boolean
    install: InstallPrompt
    onSessionChanged: () => Promise<void>
  } = $props()

  let security = $state<AccountSecurity | null>(null)
  let groups = $state<MemberGroup[]>([])
  let storage = $state<StorageUsage | null>(null)
  const loading = new Task()
  const choosing = new Task()

  // An empty choice follows the browser's languages.
  async function chooseLanguage(event: Event) {
    const choice = event.currentTarget as HTMLSelectElement
    const language = choice.value
    if (await choosing.run(() => api.put('/api/account/language', { language: language === '' ? null : language }))) {
      await onSessionChanged()
    } else {
      choice.value = user.language ?? ''
    }
  }

  async function load() {
    await loading.run(async () => {
      ;[security, groups, storage] = await Promise.all([
        api.get<AccountSecurity>('/api/account/security'),
        api.get<MemberGroup[]>('/api/account/groups'),
        api.get<StorageUsage>('/api/account/storage'),
      ])
    })
  }

  // A change of second factor renews the session, so the profile shown in the header is read again too.
  async function securityChanged() {
    await onSessionChanged()
    await load()
  }

  onMount(() => {
    void load()
  })
</script>

<h2>{t('account.title')}</h2>
<section class="card">
  <p><strong>{user.displayName}</strong> <span class="muted">({user.userName})</span></p>
  {#if groups.length > 0}
    <p>{t('account.groups', { names: groups.map((group) => group.name).join(', ') })}</p>
  {:else}
    <p class="muted">{t('account.no-group')}</p>
  {/if}
  {#if storage}
    <p>{t('account.storage')} {usageText(storage.usedBytes, storage.limitBytes)}<span class="muted">{t('account.trash-included')}</span></p>
    {#if storage.limitBytes !== null}
      <progress max={Math.max(storage.limitBytes, 1)} value={Math.min(storage.usedBytes, storage.limitBytes)} aria-label={t('account.storage-used')}></progress>
    {/if}
  {/if}
  <label class="language">
    {t('account.language')}
    <select value={user.language ?? ''} onchange={chooseLanguage} disabled={choosing.busy}>
      <option value="">{t('account.language.browser')}</option>
      {#each languages as language (language.tag)}
        <option value={language.tag} lang={language.tag}>{language.name}</option>
      {/each}
    </select>
  </label>
  <ErrorText message={choosing.error} />
</section>

<style>
  .language {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 8px;
  }

  progress {
    width: 100%;
    max-width: 360px;
    height: 8px;
    accent-color: var(--accent);
  }
</style>

<ErrorText message={loading.error} />
<InstallSection {install} />
<NotificationsSection {api} />
<PushSection {api} />
{#if chatOn}
  <PresenceSection {api} />
{/if}
<PasswordSection {api} {onSessionChanged} />
{#if security}
  <PasskeySection {api} {security} onChanged={securityChanged} />
  <AuthenticatorSection {api} {security} onChanged={securityChanged} />
{/if}
{#if davOn}
  <AppPasswordsSection {api} userName={user.userName} {calendarsOn} />
{/if}
<ApiTokensSection {api} isAdministrator={user.isAdministrator} />
