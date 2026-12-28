<script lang="ts">
  import { onMount } from 'svelte'
  import type { ApiClient } from '../lib/api'
  import type { IncomingShare, ShareSummary } from '../lib/contracts'
  import { t } from '../lib/i18n.svelte'
  import { kindOf } from '../lib/kinds'
  import { parentOf } from '../lib/files'
  import { hrefOf } from '../lib/router'
  import { Task } from '../lib/task.svelte'
  import ErrorText from '../components/ErrorText.svelte'
  import KindIcon from '../components/KindIcon.svelte'
  import SharePanel from '../components/SharePanel.svelte'

  let { api }: { api: ApiClient } = $props()

  let incoming = $state<IncomingShare[]>([])
  let owned = $state<ShareSummary[]>([])
  let managing = $state<{ shareId: string; name: string; isOwner: boolean } | null>(null)
  const loading = new Task()

  const labels: Record<IncomingShare['right'], string> = { read: 'shared.right.read', write: 'shared.right.write', manage: 'shared.right.manage' }

  async function load() {
    await loading.run(async () => {
      ;[incoming, owned] = await Promise.all([api.get<IncomingShare[]>('/api/shares/incoming'), api.get<ShareSummary[]>('/api/shares')])
    })
  }

  async function closePanel() {
    managing = null
    await load()
  }

  onMount(() => {
    void load()
  })
</script>

<h2>{t('shared.title')}</h2>
<ErrorText message={loading.error} />

{#if managing !== null}
  <!-- A new panel for each share: it reads its share once, when it opens. -->
  {#key managing.shareId}
    <SharePanel {api} target={{ shareId: managing.shareId }} name={managing.name} isOwner={managing.isOwner} onClose={closePanel} />
  {/key}
{/if}

<section class="card">
  <h3>{t('shared.with-you-title')}</h3>
  {#if incoming.length === 0}
    <p class="muted">{t('shared.none-incoming')}</p>
  {:else}
    <table aria-label={t('shared.with-you-title')}>
      <thead><tr><th scope="col">{t('shared.column.name')}</th><th scope="col">{t('shared.column.owner')}</th><th scope="col">{t('shared.column.your-right')}</th><th scope="col"></th></tr></thead>
      <tbody>
        {#each incoming as share (share.id)}
          <tr>
            <td><a class="shared" href={hrefOf({ name: 'files', share: share.id, path: '' })}><KindIcon kind={kindOf(share.name, !share.isFile)} size={24} />{share.name}</a></td>
            <td>{share.ownerName}</td>
            <td>{t(labels[share.right])}</td>
            <td>
              {#if share.right === 'manage'}
                <button type="button" class="secondary" onclick={() => (managing = { shareId: share.id, name: share.name, isOwner: false })} aria-label={t('shared.manage-label', { name: share.name })}>{t('shared.manage')}</button>
              {/if}
            </td>
          </tr>
        {/each}
      </tbody>
    </table>
  {/if}
</section>

<section class="card">
  <h3>{t('shared.by-you-title')}</h3>
  {#if owned.length === 0}
    <p class="muted">{t('shared.none-owned')}</p>
  {:else}
    <table aria-label={t('shared.by-you-title')}>
      <thead><tr><th scope="col">{t('shared.column.name')}</th><th scope="col">{t('shared.column.with')}</th><th scope="col"></th></tr></thead>
      <tbody>
        {#each owned as share (share.id)}
          <tr>
            <!-- A file has no page of its own: the link opens the folder that holds it. -->
            <td><a class="shared" href={hrefOf({ name: 'files', path: share.isFile ? parentOf(share.path) : share.path })}><KindIcon kind={kindOf(share.name, !share.isFile)} size={24} />{share.path}</a></td>
            <td>{share.grants.length === 0 ? t('shared.nobody-yet') : share.grants.map((grant) => grant.name).join(', ')}</td>
            <td><button type="button" class="secondary" onclick={() => (managing = { shareId: share.id, name: share.name, isOwner: true })} aria-label={t('shared.manage-label', { name: share.name })}>{t('shared.manage')}</button></td>
          </tr>
        {/each}
      </tbody>
    </table>
  {/if}
</section>

<section class="card">
  <h3>{t('shared.links-title')}</h3>
  <p class="muted">{t('shared.links-elsewhere')} <a href={hrefOf({ name: 'links' })}>{t('shared.links-open')}</a></p>
</section>

<style>
  .shared {
    display: inline-flex;
    align-items: center;
    gap: 8px;
    overflow-wrap: anywhere;
  }
</style>
