<script lang="ts">
  import { onMount } from 'svelte'
  import { apiPath, type ApiClient } from '../lib/api'
  import type { IncomingShare, LinkSummary, ShareSummary } from '../lib/contracts'
  import { formatDateTime } from '../lib/forms'
  import { linkUseText } from '../lib/links'
  import { t } from '../lib/i18n.svelte'
  import { hrefOf } from '../lib/router'
  import { Task } from '../lib/task.svelte'
  import ErrorText from '../components/ErrorText.svelte'
  import SharePanel from '../components/SharePanel.svelte'
  import { PendingQuestion } from '../lib/questions.svelte'
  import QuestionDialog from '../components/QuestionDialog.svelte'

  let { api }: { api: ApiClient } = $props()

  let incoming = $state<IncomingShare[]>([])
  let owned = $state<ShareSummary[]>([])
  let links = $state<LinkSummary[]>([])
  let managing = $state<{ shareId: string; isOwner: boolean } | null>(null)
  const loading = new Task()

  const labels: Record<IncomingShare['right'], string> = { read: 'shared.right.read', write: 'shared.right.write', manage: 'shared.right.manage' }

  async function load() {
    await loading.run(async () => {
      ;[incoming, owned, links] = await Promise.all([
        api.get<IncomingShare[]>('/api/shares/incoming'),
        api.get<ShareSummary[]>('/api/shares'),
        api.get<LinkSummary[]>('/api/links'),
      ])
    })
  }

  const questions = new PendingQuestion()

  function revoke(link: LinkSummary) {
    questions.ask({
      title: t('shared.revoke-confirm', { name: link.name }),
      message: t('shared.revoke-detail'),
      confirmLabel: t('shared.revoke'),
      danger: true,
      run: async () => {
        await loading.run(() => api.delete(apiPath('links', link.id)))
        await load()
      },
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
  <SharePanel {api} target={{ shareId: managing.shareId }} isOwner={managing.isOwner} onClose={closePanel} />
{/if}

<section class="card">
  <h3>{t('shared.with-you-title')}</h3>
  {#if incoming.length === 0}
    <p class="muted">{t('shared.none-incoming')}</p>
  {:else}
    <table aria-label={t('shared.with-you-title')}>
      <thead><tr><th scope="col">{t('shared.column.folder')}</th><th scope="col">{t('shared.column.owner')}</th><th scope="col">{t('shared.column.your-right')}</th><th scope="col"></th></tr></thead>
      <tbody>
        {#each incoming as share (share.id)}
          <tr>
            <td><a href={hrefOf({ name: 'files', share: share.id, path: '' })}>{share.name}</a></td>
            <td>{share.ownerName}</td>
            <td>{t(labels[share.right])}</td>
            <td>
              {#if share.right === 'manage'}
                <button type="button" class="secondary" onclick={() => (managing = { shareId: share.id, isOwner: false })} aria-label={t('shared.manage-label', { name: share.name })}>{t('shared.manage')}</button>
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
      <thead><tr><th scope="col">{t('shared.column.folder')}</th><th scope="col">{t('shared.column.with')}</th><th scope="col"></th></tr></thead>
      <tbody>
        {#each owned as share (share.id)}
          <tr>
            <td><a href={hrefOf({ name: 'files', path: share.path })}>{share.path}</a></td>
            <td>{share.grants.length === 0 ? t('shared.nobody-yet') : share.grants.map((grant) => grant.name).join(', ')}</td>
            <td><button type="button" class="secondary" onclick={() => (managing = { shareId: share.id, isOwner: true })} aria-label={t('shared.manage-label', { name: share.name })}>{t('shared.manage')}</button></td>
          </tr>
        {/each}
      </tbody>
    </table>
  {/if}
</section>

<section class="card">
  <h3>{t('shared.links-title')}</h3>
  {#if links.length === 0}
    <p class="muted">{t('shared.none-links')}</p>
  {:else}
    <table aria-label={t('shared.links-title')}>
      <thead>
        <tr><th scope="col">{t('shared.column.path')}</th><th scope="col">{t('shared.column.expires')}</th><th scope="col">{t('shared.column.downloads')}</th><th scope="col">{t('shared.column.password')}</th><th scope="col"></th></tr>
      </thead>
      <tbody>
        {#each links as link (link.id)}
          <tr>
            <td>{link.path}{link.isFolder ? '/' : ''}</td>
            <td>{formatDateTime(link.expiresAt)}</td>
            <td>{linkUseText(link)}{link.isDrop ? ` · ${t('shared.kind-drop')}` : ''}</td>
            <td>{link.hasPassword ? t('shared.yes') : t('shared.no')}</td>
            <td><button type="button" class="danger" onclick={() => revoke(link)} aria-label={t('shared.revoke-label', { name: link.name })}>{t('shared.revoke')}</button></td>
          </tr>
        {/each}
      </tbody>
    </table>
  {/if}
</section>

<QuestionDialog pending={questions} />
