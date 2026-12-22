<script lang="ts">
  import type { ApiClient } from '../lib/api'
  import { t } from '../lib/i18n.svelte'
  import AllowedNetworksPanel from '../components/AllowedNetworksPanel.svelte'
  import BlockListPanel from '../components/BlockListPanel.svelte'
  import DiagnosticsPanel from '../components/DiagnosticsPanel.svelte'
  import GroupsPanel from '../components/GroupsPanel.svelte'
  import LockdownBanner from '../components/LockdownBanner.svelte'
  import SettingsPanel from '../components/SettingsPanel.svelte'
  import StoragePanel from '../components/StoragePanel.svelte'
  import UsersPanel from '../components/UsersPanel.svelte'

  let { api }: { api: ApiClient } = $props()

  const tabs = [
    { id: 'users', label: 'admin.tab.users' },
    { id: 'groups', label: 'admin.tab.groups' },
    { id: 'storage', label: 'admin.tab.storage' },
    { id: 'blocked', label: 'admin.tab.blocked' },
    { id: 'allowed', label: 'admin.tab.allowed' },
    { id: 'settings', label: 'admin.tab.settings' },
    { id: 'diagnostics', label: 'admin.tab.diagnostics' },
  ] as const

  let tab = $state<(typeof tabs)[number]['id']>('users')
</script>

<h2>{t('admin.title')}</h2>
<LockdownBanner {api} />
<div class="tabs" role="tablist">
  {#each tabs as entry (entry.id)}
    <button type="button" role="tab" aria-selected={tab === entry.id} onclick={() => (tab = entry.id)}>
      {t(entry.label)}
    </button>
  {/each}
</div>

<div role="tabpanel">
  {#if tab === 'users'}
    <UsersPanel {api} />
  {:else if tab === 'groups'}
    <GroupsPanel {api} />
  {:else if tab === 'storage'}
    <StoragePanel {api} />
  {:else if tab === 'blocked'}
    <BlockListPanel {api} />
  {:else if tab === 'allowed'}
    <AllowedNetworksPanel {api} />
  {:else if tab === 'settings'}
    <SettingsPanel {api} />
  {:else}
    <DiagnosticsPanel {api} />
  {/if}
</div>

<style>
  .tabs {
    display: flex;
    flex-wrap: wrap;
    gap: 4px;
    margin-bottom: 20px;
    padding-bottom: 12px;
    border-bottom: 1px solid var(--border);
  }

  .tabs button {
    border-color: transparent;
    background: transparent;
    color: var(--secondary);
  }

  .tabs button:hover {
    background: var(--sunken);
    color: var(--text);
  }

  .tabs button[aria-selected='true'] {
    background: var(--accent-soft);
    color: var(--accent);
  }
</style>
