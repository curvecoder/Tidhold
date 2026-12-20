<script lang="ts">
  import { onMount } from 'svelte'
  import type { ApiClient } from '../lib/api'
  import type { AccountProfile, AccountSecurity, MemberGroup, StorageUsage } from '../lib/contracts'
  import { usageText } from '../lib/quotas'
  import { Task } from '../lib/task.svelte'
  import AuthenticatorSection from '../components/AuthenticatorSection.svelte'
  import ErrorText from '../components/ErrorText.svelte'
  import PasskeySection from '../components/PasskeySection.svelte'
  import PasswordSection from '../components/PasswordSection.svelte'

  let { api, user, onSessionChanged }: { api: ApiClient; user: AccountProfile; onSessionChanged: () => Promise<void> } = $props()

  let security = $state<AccountSecurity | null>(null)
  let groups = $state<MemberGroup[]>([])
  let storage = $state<StorageUsage | null>(null)
  const loading = new Task()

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

<h2>Your account</h2>
<section class="card">
  <p><strong>{user.displayName}</strong> <span class="muted">({user.userName})</span></p>
  {#if groups.length > 0}
    <p>Groups: {groups.map((group) => group.name).join(', ')}</p>
  {:else}
    <p class="muted">You are not in any group.</p>
  {/if}
  {#if storage}
    <p>Storage: {usageText(storage.usedBytes, storage.limitBytes)}<span class="muted">, trash included</span></p>
    {#if storage.limitBytes !== null}
      <progress max={Math.max(storage.limitBytes, 1)} value={Math.min(storage.usedBytes, storage.limitBytes)} aria-label="Storage used"></progress>
    {/if}
  {/if}
</section>

<style>
  progress {
    width: 100%;
    max-width: 360px;
    height: 8px;
    accent-color: var(--accent);
  }
</style>

<ErrorText message={loading.error} />
<PasswordSection {api} {onSessionChanged} />
{#if security}
  <PasskeySection {api} {security} onChanged={securityChanged} />
  <AuthenticatorSection {api} {security} onChanged={securityChanged} />
{/if}
