<script lang="ts">
  import type { StorageUsage } from '../lib/contracts'
  import { t, tn } from '../lib/i18n.svelte'
  import type { IconName } from '../lib/icons'
  import type { Section } from '../lib/navigation'
  import { usageText, usedShare } from '../lib/quotas'
  import Icon from './Icon.svelte'

  let {
    section,
    chatOn,
    chatUnread,
    activityUnread,
    calendarsOn,
    isAdministrator,
    storage,
  }: {
    section: Section
    chatOn: boolean
    chatUnread: number
    activityUnread: number
    calendarsOn: boolean
    isAdministrator: boolean
    storage: StorageUsage | null
  } = $props()

  interface Item {
    section: Section
    href: string
    icon: IconName
    label: string
    unread?: number
    unreadLabel?: string
    testid?: string
  }

  const files = $derived<Item[]>([
    { section: 'files', href: '#/', icon: 'folder', label: t('app.nav.files') },
    { section: 'shared', href: '#/shared', icon: 'shared', label: t('app.nav.shared') },
    { section: 'links', href: '#/links', icon: 'link', label: t('app.nav.links') },
    { section: 'trash', href: '#/trash', icon: 'trash', label: t('app.nav.trash') },
  ])

  const communication = $derived<Item[]>([
    ...(chatOn ? [{ section: 'chat', href: '#/chat', icon: 'chat', label: t('app.nav.chat'), unread: chatUnread, unreadLabel: tn('app.nav.chat-unread', chatUnread) } satisfies Item] : []),
    {
      section: 'activity',
      href: '#/activity',
      icon: 'activity',
      label: t('app.nav.activity'),
      unread: activityUnread,
      unreadLabel: tn('app.nav.activity-unread', activityUnread),
      testid: 'activity-unread',
    },
    ...(calendarsOn ? [{ section: 'calendars', href: '#/calendars', icon: 'calendar', label: t('app.nav.calendars') } satisfies Item] : []),
  ])

  const share = $derived(storage === null ? null : usedShare(storage.usedBytes, storage.limitBytes))
</script>

{#snippet link(item: Item)}
  <li>
    <a
      href={item.href}
      aria-current={section === item.section ? 'page' : undefined}
      aria-label={item.unread !== undefined && item.unread > 0 ? item.unreadLabel : undefined}
    >
      <Icon name={item.icon} tone={item.section === 'files' ? 'blue' : undefined} />
      <span class="label">{item.label}</span>
      {#if item.unread !== undefined && item.unread > 0}<span class="count" aria-hidden="true" data-testid={item.testid}>{item.unread}</span>{/if}
    </a>
  </li>
{/snippet}

<h1 class="brand">
  <a href="#/"><Icon name="folder" tone="accent" size={24} />Tidhold</a>
</h1>
<nav aria-label={t('app.nav.label')}>
  <ul>
    {#each files as item (item.section)}{@render link(item)}{/each}
  </ul>
  <p class="group" id="side-communication">{t('app.nav.group.communication')}</p>
  <ul aria-labelledby="side-communication">
    {#each communication as item (item.section)}{@render link(item)}{/each}
  </ul>
  {#if isAdministrator}
    <p class="group" id="side-server">{t('app.nav.group.server')}</p>
    <ul aria-labelledby="side-server">
      {@render link({ section: 'admin', href: '#/admin', icon: 'administration', label: t('app.nav.administration') })}
    </ul>
  {/if}
</nav>
{#if storage !== null}
  <div class="gauge" data-testid="storage-gauge">
    <p>{usageText(storage.usedBytes, share === null ? null : storage.limitBytes)}</p>
    {#if share !== null}
      <progress max="100" value={share} aria-label={t('account.storage-used')}></progress>
    {/if}
  </div>
{/if}

<style>
  .brand {
    margin: 0;
    padding: 4px 8px 16px;
    font-size: 17px;
    font-weight: 600;
  }

  .brand a {
    display: inline-flex;
    align-items: center;
    gap: 8px;
    color: inherit;
    text-decoration: none;
  }

  nav {
    display: grid;
    gap: 0;
  }

  ul {
    display: grid;
    gap: 2px;
    margin: 0;
    padding: 0;
    list-style: none;
  }

  .group {
    margin: 0;
    padding: 16px 8px 4px;
    font-size: 12px;
    color: var(--muted);
  }

  nav a {
    display: flex;
    align-items: center;
    gap: 12px;
    min-height: 36px;
    padding: 0 8px;
    border-radius: var(--radius-control);
    font-size: 14px;
    color: var(--text);
    text-decoration: none;
    transition: background-color 120ms var(--ease);
  }

  nav a:hover {
    background: var(--sunken);
  }

  nav a[aria-current='page'] {
    background: var(--accent-soft);
    font-weight: 500;
  }

  .label {
    min-width: 0;
    overflow: hidden;
    text-overflow: ellipsis;
    white-space: nowrap;
  }

  .count {
    margin-left: auto;
    border-radius: 10px;
    padding: 0 6px;
    background: var(--accent);
    color: var(--accent-text);
    font-size: 12px;
    font-variant-numeric: tabular-nums;
    line-height: 18px;
  }

  .gauge {
    margin-top: auto;
    padding: 16px 8px 4px;
    font-size: 12px;
    color: var(--muted);
  }

  .gauge p {
    margin: 0 0 8px;
  }

  progress {
    display: block;
    width: 100%;
    height: 6px;
    accent-color: var(--accent);
  }

  @media (max-width: 40rem) {
    nav a {
      min-height: 44px;
    }
  }
</style>
