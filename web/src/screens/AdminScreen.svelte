<script lang="ts">
  import type { ApiClient } from '../lib/api'
  import BlockListPanel from '../components/BlockListPanel.svelte'
  import GroupsPanel from '../components/GroupsPanel.svelte'
  import StoragePanel from '../components/StoragePanel.svelte'
  import UsersPanel from '../components/UsersPanel.svelte'

  let { api }: { api: ApiClient } = $props()

  const tabs = [
    { id: 'users', label: 'Users' },
    { id: 'groups', label: 'Groups' },
    { id: 'storage', label: 'Storage' },
    { id: 'blocked', label: 'Blocked networks' },
  ] as const

  let tab = $state<(typeof tabs)[number]['id']>('users')
</script>

<h2>Administration</h2>
<div class="actions tabs" role="tablist">
  {#each tabs as entry (entry.id)}
    <button type="button" role="tab" aria-selected={tab === entry.id} class={tab === entry.id ? '' : 'secondary'} onclick={() => (tab = entry.id)}>
      {entry.label}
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
  {:else}
    <BlockListPanel {api} />
  {/if}
</div>

<style>
  .tabs {
    margin-bottom: 1rem;
  }
</style>
