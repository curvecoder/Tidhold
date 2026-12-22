<script lang="ts">
  import { onMount } from 'svelte'
  import { ApiClient, describeError } from './lib/api'
  import type { SignInState } from './lib/contracts'
  import { fetchReadiness, type Readiness } from './lib/readiness'
  import { Uploads } from './lib/uploads.svelte'
  import { InstallPrompt } from './lib/install.svelte'
  import { clearOwnCaches } from './lib/shell'
  import { Chat } from './lib/chat.svelte'
  import { PresenceHeartbeat } from './lib/presence'
  import ChatScreen from './screens/ChatScreen.svelte'
  import MessageCircle from '@lucide/svelte/icons/message-circle'
  import UploadPanel from './components/UploadPanel.svelte'
  import PlayerBar from './components/PlayerBar.svelte'
  import { Player } from './lib/player.svelte'
  import { hrefOf, parseRoute, type Route } from './lib/router'
  import { languages, pickLanguage, t, tn, useLanguage } from './lib/i18n.svelte'
  import AccountScreen from './screens/AccountScreen.svelte'
  import AdminScreen from './screens/AdminScreen.svelte'
  import FilesScreen from './screens/FilesScreen.svelte'
  import SharedScreen from './screens/SharedScreen.svelte'
  import TrashScreen from './screens/TrashScreen.svelte'
  import ActivityScreen from './screens/ActivityScreen.svelte'
  import { activityRefreshMilliseconds } from './lib/activity'
  import type { ActivityFeed } from './lib/contracts'
  import Bell from '@lucide/svelte/icons/bell'
  import SearchScreen from './screens/SearchScreen.svelte'
  import Search from '@lucide/svelte/icons/search'
  import LinkScreen from './screens/LinkScreen.svelte'
  import SetupScreen from './screens/SetupScreen.svelte'
  import SignInScreen from './screens/SignInScreen.svelte'
  import Archive from '@lucide/svelte/icons/archive'
  import Folder from '@lucide/svelte/icons/folder'
  import LogOut from '@lucide/svelte/icons/log-out'
  import Shield from '@lucide/svelte/icons/shield'
  import Trash2 from '@lucide/svelte/icons/trash-2'
  import User from '@lucide/svelte/icons/user'
  import Users from '@lucide/svelte/icons/users'

  const labels: Record<Readiness | 'checking', string> = {
    checking: 'app.readiness.checking',
    ready: 'app.readiness.ready',
    'not-ready': 'app.readiness.not-ready',
    unreachable: 'app.readiness.unreachable',
  }

  const api = new ApiClient()
  let readiness = $state<Readiness | 'checking'>('checking')
  let route = $state<Route>(parseRoute(location.hash))
  let session = $state<SignInState | null>(null)
  let loadError = $state('')
  const section = $derived(
    route.name === 'account' ? 'account' : route.name === 'admin' ? 'admin' : route.name === 'chat' ? 'chat' : route.name === 'trash' ? 'trash' : route.name === 'activity' ? 'activity' : route.name === 'shared' || (route.name === 'files' && route.share !== undefined) ? 'shared' : 'files',
  )

  let searchText = $state('')

  function searchFor(event: SubmitEvent) {
    event.preventDefault()
    const query = searchText.trim()
    if (query !== '') {
      window.location.hash = hrefOf({ name: 'search', query })
    }
  }

  // Kept by the application, not by a screen, so uploads go on and stay visible on every page.
  const uploads = new Uploads(api)

  // Kept by the application too, so the music goes on while the user moves between pages. The audio element sits in the
  // page, outside every screen, and the lock screen of a phone drives it when the browser has the Media Session API.
  const audio = document.createElement('audio')
  audio.preload = 'metadata'
  audio.dataset.testid = 'player-audio'
  const player = new Player(
    audio,
    'mediaSession' in navigator && typeof MediaMetadata === 'function'
      ? { mediaSession: navigator.mediaSession, createMetadata: (init) => new MediaMetadata(init) }
      : undefined,
  )

  // The music of one account never plays on for the next: it stops on sign-out and whenever someone else signs in.
  const playerAccount = $derived(session?.user?.userName)
  $effect(() => {
    void playerAccount
    return () => player.stop()
  })

  // Kept by the application: the browser offers the installation once, early, whatever screen is open.
  const install = new InstallPrompt({
    userAgent: navigator.userAgent,
    maxTouchPoints: navigator.maxTouchPoints,
    standalone: window.matchMedia('(display-mode: standalone)').matches || ('standalone' in navigator && navigator.standalone === true),
    addEventListener: (type, listener) => window.addEventListener(type, listener),
    removeEventListener: (type, listener) => window.removeEventListener(type, listener),
  })

  // Kept by the application too, so the number of unread messages shows on every page.
  const chat = new Chat(api, (url) => new EventSource(url))
  const heartbeat = new PresenceHeartbeat(api)
  let chatError = $state('')
  const chatOn = $derived(session?.user != null && (session.modules ?? []).includes('chat'))
  const davOn = $derived((session?.modules ?? []).includes('dav'))
  const calendarsOn = $derived((session?.modules ?? []).includes('calendars'))
  const chatAccount = $derived(chatOn ? session?.user?.userName : undefined)

  // One stream per signed-in account: it restarts when someone else signs in, and stops on sign-out.
  $effect(() => {
    if (chatAccount === undefined) {
      return
    }

    chatError = ''
    chat.start().catch((error: unknown) => (chatError = describeError(error)))
    heartbeat.start()
    return () => {
      heartbeat.stop()
      chat.stop()
    }
  })

  // The badge of the activity item: read at sign-in, then every few minutes while the tab stays open.
  let activityUnread = $state(0)
  const activityAccount = $derived(session?.user?.userName)

  async function refreshActivity() {
    try {
      activityUnread = (await api.get<ActivityFeed>('/api/activity')).unread
    } catch (error) {
      // A missed count only leaves the badge as it was. The next refresh reads it again, and the screen shows any error.
      console.warn('The activity count could not be read.', error)
    }
  }

  $effect(() => {
    if (activityAccount === undefined) {
      activityUnread = 0
      return
    }

    void refreshActivity()
    const timer = window.setInterval(() => void refreshActivity(), activityRefreshMilliseconds)
    return () => window.clearInterval(timer)
  })

  // Closing or reloading the tab would stop the uploads that are left.
  $effect(() => {
    if (!uploads.running) {
      return
    }

    const warn = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', warn)
    return () => window.removeEventListener('beforeunload', warn)
  })

  async function refresh() {
    try {
      session = await api.state<SignInState>()
      useLanguage(pickLanguage(session.user?.language, navigator.languages, languages.map((language) => language.tag)))
      loadError = ''
    } catch (error) {
      loadError = describeError(error)
    }
  }

  function go(target: Route) {
    location.hash = hrefOf(target)
  }

  async function signedIn() {
    await refresh()
    go({ name: 'home' })
  }

  async function signOut() {
    player.stop()
    uploads.cancelAll()
    uploads.clearFinished()
    clearOwnCaches(window.caches).catch((error: unknown) => console.warn('The offline copy of the app could not be cleared.', error))
    try {
      await api.post('/api/auth/sign-out')
    } finally {
      await refresh()
      go({ name: 'home' })
    }
  }

  onMount(() => {
    const followHash = () => (route = parseRoute(location.hash))
    window.addEventListener('hashchange', followHash)
    document.body.append(audio)
    const stopInstall = install.start()
    void refresh()

    const controller = new AbortController()
    fetchReadiness(fetch, controller.signal).then(
      (state) => (readiness = state),
      (error: unknown) => {
        if (!controller.signal.aborted) {
          throw error
        }
      },
    )
    return () => {
      window.removeEventListener('hashchange', followHash)
      stopInstall()
      controller.abort()
      player.stop()
      audio.remove()
    }
  })
</script>

<header>
  <h1>
    <a href="#/"><span class="mark" aria-hidden="true"><Archive size={18} strokeWidth={1.75} /></span>Tidhold</a>
  </h1>
  {#if session?.user}
    <nav aria-label={t('app.nav.label')}>
      <a href="#/" aria-current={section === 'files' ? 'page' : undefined}><Folder size={16} strokeWidth={1.75} aria-hidden="true" />{t('app.nav.files')}</a>
      <a href="#/shared" aria-current={section === 'shared' ? 'page' : undefined}><Users size={16} strokeWidth={1.75} aria-hidden="true" />{t('app.nav.shared')}</a>
      <a href="#/trash" aria-current={section === 'trash' ? 'page' : undefined}><Trash2 size={16} strokeWidth={1.75} aria-hidden="true" />{t('app.nav.trash')}</a>
      <a href="#/activity" aria-current={section === 'activity' ? 'page' : undefined} aria-label={activityUnread > 0 ? tn('app.nav.activity-unread', activityUnread) : undefined}>
        <Bell size={16} strokeWidth={1.75} aria-hidden="true" />{t('app.nav.activity')}
        {#if activityUnread > 0}<span class="count" aria-hidden="true" data-testid="activity-unread">{activityUnread}</span>{/if}
      </a>
      {#if chatOn}
        <a href="#/chat" aria-current={section === 'chat' ? 'page' : undefined} aria-label={chat.unread > 0 ? tn('app.nav.chat-unread', chat.unread) : undefined}>
          <MessageCircle size={16} strokeWidth={1.75} aria-hidden="true" />{t('app.nav.chat')}
          {#if chat.unread > 0}<span class="count" aria-hidden="true">{chat.unread}</span>{/if}
        </a>
      {/if}
      {#if session.user.isAdministrator}
        <a href="#/admin" aria-current={section === 'admin' ? 'page' : undefined}><Shield size={16} strokeWidth={1.75} aria-hidden="true" />{t('app.nav.administration')}</a>
      {/if}
    </nav>
    <form class="search" role="search" onsubmit={searchFor}>
      <Search size={16} strokeWidth={1.75} aria-hidden="true" />
      <input type="search" name="q" bind:value={searchText} placeholder={t('search.placeholder')} aria-label={t('search.label')} maxlength="255" />
    </form>
    <div class="who">
      <a href="#/account" aria-current={section === 'account' ? 'page' : undefined}><User size={16} strokeWidth={1.75} aria-hidden="true" />{session.user.displayName}</a>
      <button type="button" class="icon" onclick={signOut} aria-label={t('app.sign-out')} title={t('app.sign-out')}><LogOut size={16} strokeWidth={1.75} aria-hidden="true" /></button>
    </div>
  {/if}
</header>

<main>
  {#if loadError}
    <p class="error" role="alert">{loadError}</p>
    <button type="button" onclick={refresh}>{t('app.try-again')}</button>
  {:else if session === null}
    <p class="muted">{t('app.loading')}</p>
  {:else if route.name === 'link'}
    <div class="narrow"><LinkScreen {api} token={route.token} /></div>
  {:else if session.setupRequired}
    <div class="narrow"><SetupScreen {api} onDone={signedIn} /></div>
  {:else if session.user === null}
    <div class="narrow"><SignInScreen {api} onSignedIn={signedIn} /></div>
  {:else}
    <UploadPanel {uploads} />
  {/if}
  {#if loadError || session === null || route.name === 'link' || !session.user}
    <!-- Shown above. -->
  {:else if route.name === 'account'}
    <AccountScreen {api} user={session.user} {davOn} {chatOn} {calendarsOn} {install} onSessionChanged={refresh} />
  {:else if route.name === 'admin' && !session.user.isAdministrator}
    <p>{t('app.admin.only')}</p>
  {:else if route.name === 'admin' && !session.user.secondFactorUsed}
    <section class="card">
      <h2>{t('app.nav.administration')}</h2>
      <p>{t('app.admin.second-factor')}</p>
      <p>{t('app.admin.no-second-factor')} <a href="#/account">{t('app.admin.account-page')}</a></p>
    </section>
  {:else if route.name === 'admin'}
    <AdminScreen {api} />
  {:else if route.name === 'shared'}
    <SharedScreen {api} />
  {:else if route.name === 'trash'}
    <TrashScreen {api} />
  {:else if route.name === 'activity'}
    <ActivityScreen {api} onRead={() => (activityUnread = 0)} />
  {:else if route.name === 'search'}
    <SearchScreen {api} query={route.query} />
  {:else if route.name === 'chat' && chatOn}
    <ChatScreen {chat} conversation={route.conversation} error={chatError} />
  {:else if route.name === 'not-found'}
    <p>{t('app.not-found')} <a href="#/">{t('app.back-to-files')}</a></p>
  {:else}
    <FilesScreen {api} {uploads} {player} path={route.name === 'files' ? route.path : ''} share={route.name === 'files' ? route.share : undefined} />
  {/if}
</main>

<footer>
  <p role="status" data-testid="server-readiness" data-state={readiness} class="readiness"><span class="dot" aria-hidden="true"></span>{t(labels[readiness])}</p>
</footer>

{#if session?.user}
  <PlayerBar {player} />
{/if}

<style>
  header {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 8px 24px;
    min-height: 56px;
    box-sizing: border-box;
    padding: 8px 24px;
    background: var(--surface);
    border-bottom: 1px solid var(--border);
  }

  h1 {
    margin: 0;
    font-size: 17px;
    font-weight: 600;
  }

  h1 a {
    display: inline-flex;
    align-items: center;
    gap: 8px;
    color: inherit;
    text-decoration: none;
  }

  .mark {
    display: inline-grid;
    place-items: center;
    width: 28px;
    height: 28px;
    border-radius: 8px;
    background: var(--accent);
    color: var(--accent-text);
  }

  nav,
  .who {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 4px;
  }

  .search {
    display: inline-flex;
    align-items: center;
    gap: 8px;
    margin-left: auto;
    padding-left: 12px;
    border: 1px solid var(--border-strong);
    border-radius: var(--radius-control);
    background: var(--background);
    color: var(--muted);
  }

  .search:focus-within {
    border-color: var(--accent);
  }

  .search input {
    width: 14rem;
    min-height: 32px;
    padding: 0 12px 0 0;
    border: none;
    background: transparent;
    box-shadow: none;
  }

  .search input:focus {
    outline: none;
  }

  @media (max-width: 40rem) {
    .search {
      order: 3;
      width: 100%;
      margin-left: 0;
    }

    .search input {
      flex: 1;
      width: auto;
    }
  }

  nav a,
  .who a {
    display: inline-flex;
    align-items: center;
    gap: 8px;
    min-height: 32px;
    padding: 0 12px;
    border-radius: var(--radius-control);
    font-size: 14px;
    font-weight: 500;
    color: var(--secondary);
    text-decoration: none;
    transition:
      background-color 120ms var(--ease),
      color 120ms var(--ease);
  }

  nav a:hover,
  .who a:hover {
    background: var(--sunken);
    color: var(--text);
  }

  .count {
    border-radius: 10px;
    padding: 0 6px;
    background: var(--accent);
    color: var(--accent-text);
    font-size: 12px;
    font-variant-numeric: tabular-nums;
    line-height: 18px;
  }

  nav a[aria-current='page'],
  .who a[aria-current='page'] {
    background: var(--accent-soft);
    color: var(--accent);
  }

  main,
  footer {
    max-width: 1120px;
    margin: 0 auto;
    padding: 32px 24px 0;
  }

  footer {
    padding-bottom: 24px;
  }

  /* Screens before an account is open: one card, centred, like the page a public link opens. */
  .narrow {
    max-width: 440px;
    margin: 24px auto 0;
  }

  .narrow :global(section.card) {
    padding: 28px 32px;
  }

  .readiness {
    display: inline-flex;
    align-items: center;
    gap: 8px;
    font-size: 13px;
    color: var(--muted);
  }

  .dot {
    width: 6px;
    height: 6px;
    border-radius: 3px;
    background: var(--muted);
  }

  .readiness[data-state='ready'] .dot {
    background: light-dark(#3d7a4f, #7cc48f);
  }

  .readiness[data-state='not-ready'] .dot,
  .readiness[data-state='unreachable'] .dot {
    background: var(--danger);
  }

  @media (max-width: 40rem) {
    header {
      padding: 8px 12px;
      gap: 4px 8px;
    }

    nav {
      order: 3;
      width: 100%;
    }

    nav a,
    .who a {
      min-height: 40px;
    }

    main,
    footer {
      padding: 20px 12px 0;
    }

    footer {
      padding-bottom: 16px;
    }
  }
</style>
