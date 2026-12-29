<script module lang="ts">
  import { dropForeignSubscription, forgetThisDevice } from './lib/push'
  import { LazyPart } from './lib/lazy.svelte'

  // The files and sign-in screens come with the first page. The others are fetched the first time they open, each in its
  // own file, so that the first page loads less code. The worker of the installable app keeps them all (ADR 0035).
  const accountScreen = new LazyPart(() => import('./screens/AccountScreen.svelte'))
  const activityScreen = new LazyPart(() => import('./screens/ActivityScreen.svelte'))
  const adminScreen = new LazyPart(() => import('./screens/AdminScreen.svelte'))
  const calendarsScreen = new LazyPart(() => import('./screens/CalendarsScreen.svelte'))
  const chatScreen = new LazyPart(() => import('./screens/ChatScreen.svelte'))
  const linkScreen = new LazyPart(() => import('./screens/LinkScreen.svelte'))
  const searchScreen = new LazyPart(() => import('./screens/SearchScreen.svelte'))
  const setupScreen = new LazyPart(() => import('./screens/SetupScreen.svelte'))
  const publicLinksScreen = new LazyPart(() => import('./screens/PublicLinksScreen.svelte'))
  const sharedScreen = new LazyPart(() => import('./screens/SharedScreen.svelte'))
  const trashScreen = new LazyPart(() => import('./screens/TrashScreen.svelte'))
</script>

<script lang="ts">
  import { onMount, tick } from 'svelte'
  import { ApiClient, describeError } from './lib/api'
  import type { AccountProfile, ActivityFeed, SignInState, StorageUsage } from './lib/contracts'
  import { fetchReadiness, type Readiness } from './lib/readiness'
  import { fileDeletions, trashDeletions } from './lib/deletions.svelte'
  import { Uploads } from './lib/uploads.svelte'
  import { InstallPrompt } from './lib/install.svelte'
  import { clearOwnCaches } from './lib/shell'
  import { Chat } from './lib/chat.svelte'
  import { PresenceHeartbeat } from './lib/presence'
  import { trapIndexAfter } from './lib/menus'
  import { sectionOf } from './lib/navigation'
  import { Player } from './lib/player.svelte'
  import { hrefOf, parseRoute, type Route } from './lib/router'
  import { languages, pickLanguage, t, tn, useLanguage } from './lib/i18n.svelte'
  import { activityRefreshMilliseconds } from './lib/activity'
  import AccountMenu from './components/AccountMenu.svelte'
  import Icon from './components/Icon.svelte'
  import PlayerBar from './components/PlayerBar.svelte'
  import SideBar from './components/SideBar.svelte'
  import UploadPanel from './components/UploadPanel.svelte'
  import LazyView from './components/LazyView.svelte'
  import QuestionDialog from './components/QuestionDialog.svelte'
  import { unsavedText } from './lib/unsaved.svelte'
  import FilesScreen from './screens/FilesScreen.svelte'
  import SignInScreen from './screens/SignInScreen.svelte'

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
  let endedUnsaved = $state(false)
  const section = $derived(sectionOf(route))

  // Below this width the side bar leaves the page and opens as a drawer from the menu button of the top bar.
  const narrowQuery = window.matchMedia('(max-width: 48rem)')
  let narrow = $state(narrowQuery.matches)
  let drawerOpen = $state(false)
  const drawerModal = $derived(narrow && drawerOpen)
  let drawer = $state<HTMLElement>()
  let drawerButton = $state<HTMLButtonElement>()

  function focusablesOf(container: HTMLElement): HTMLElement[] {
    return [...container.querySelectorAll<HTMLElement>('a[href], button:not([disabled]), input:not([disabled]), [tabindex]:not([tabindex="-1"])')]
  }

  async function openDrawer() {
    drawerOpen = true
    await tick()
    if (drawer !== undefined) {
      focusablesOf(drawer)[0]?.focus()
    }
  }

  // The page behind stays inert until the drawer is gone, so the button takes the focus back once it has rendered.
  async function closeDrawer(returnFocus: boolean) {
    drawerOpen = false
    if (returnFocus) {
      await tick()
      drawerButton?.focus()
    }
  }

  function drawerKeydown(event: KeyboardEvent) {
    if (!drawerModal || drawer === undefined) {
      return
    }

    if (event.key === 'Escape') {
      event.preventDefault()
      void closeDrawer(true)
      return
    }

    if (event.key !== 'Tab') {
      return
    }

    const focusables = focusablesOf(drawer)
    const next = trapIndexAfter(focusables.indexOf(document.activeElement as HTMLElement), focusables.length, event.shiftKey)
    if (next !== undefined) {
      event.preventDefault()
      focusables[next].focus()
    }
  }

  // Choosing an item of the drawer opens its screen: the drawer gets out of the way.
  $effect(() => {
    void route
    drawerOpen = false
  })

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
  // So do the uploads left, the deletions shown and the last search: the next person must not see them, nor send files
  // of someone else into their own folders. Every way out comes here, "sign out everywhere" and an ended session included.
  const workAccount = $derived(session?.user?.userName)

  function forgetWork() {
    player.stop()
    uploads.cancelAll()
    uploads.clearFinished()
    fileDeletions.reset()
    trashDeletions.reset()
    searchText = ''
  }

  $effect(() => {
    void workAccount
    return forgetWork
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

  // The gauge at the bottom of the side bar: read at sign-in, after each batch of uploads, and when the user moves to
  // another section, such as the trash, where files leave or come back.
  let storage = $state<StorageUsage | null>(null)
  const storageAccount = $derived(session?.user?.userName)

  async function refreshStorage() {
    try {
      storage = await api.get<StorageUsage>('/api/account/storage')
    } catch (error) {
      // The gauge only stays as it was. The account page shows the figures with any error.
      console.warn('The storage used could not be read.', error)
    }
  }

  $effect(() => {
    void section
    void uploads.finishedBatches
    if (storageAccount === undefined) {
      storage = null
      return
    }

    void refreshStorage()
  })

  // Closing or reloading the tab would stop the uploads that are left, and lose the text not saved.
  $effect(() => {
    const warn = (event: BeforeUnloadEvent) => {
      if (uploads.busy || unsavedText.any) {
        event.preventDefault()
      }
    }
    window.addEventListener('beforeunload', warn)
    return () => window.removeEventListener('beforeunload', warn)
  })

  async function refresh() {
    try {
      session = await api.state<SignInState>()
      endedUnsaved = false
      useLanguage(pickLanguage(session.user?.language, navigator.languages, languages.map((language) => language.tag)))
      loadError = ''
    } catch (error) {
      loadError = describeError(error)
    }
  }

  function go(target: Route) {
    location.hash = hrefOf(target)
  }

  // The session ended elsewhere, or was ended: the screen in place would go on showing what it had read. Asked once per
  // sign-in, so that a server that keeps refusing is not asked again and again.
  let endChecked = false
  api.onSignedOut = () => {
    // The sign-in page would take the place of the text: it stays, to be copied. Once closed, the next refusal opens the sign-in page.
    if (unsavedText.any) {
      endedUnsaved = true
      return
    }

    if (!endChecked && session?.user) {
      endChecked = true
      void refresh()
    }
  }

  async function signedIn() {
    endChecked = false
    await refresh()
    go({ name: 'home' })
    dropForeignSubscription(api).catch((error: unknown) => console.warn('The notifications of this browser could not be checked.', error))
  }

  async function signOut() {
    forgetWork()
    clearOwnCaches(window.caches).catch((error: unknown) => console.warn('The offline copy of the app could not be cleared.', error))
    // Signing out of this browser does not change the account's stamp, so the device is forgotten here, while still signed in.
    await forgetThisDevice(api).catch((error: unknown) => console.warn('Notifications on this device could not be turned off.', error))
    try {
      await api.post('/api/auth/sign-out')
    } finally {
      await refresh()
      go({ name: 'home' })
    }
  }

  onMount(() => {
    // The address has already changed when the event comes: with unsaved text it goes back until the user has answered.
    let followed = location.hash
    const followHash = () => {
      const wanted = location.hash
      if (unsavedText.any && wanted !== followed) {
        history.replaceState(history.state, '', followed === '' ? location.pathname : followed)
        unsavedText.leave(() => (location.hash = wanted))
        return
      }

      followed = wanted
      route = parseRoute(wanted)
    }
    window.addEventListener('hashchange', followHash)
    const followWidth = () => {
      narrow = narrowQuery.matches
      if (!narrow) {
        drawerOpen = false
      }
    }
    narrowQuery.addEventListener('change', followWidth)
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
      narrowQuery.removeEventListener('change', followWidth)
      stopInstall()
      controller.abort()
      player.stop()
      audio.remove()
    }
  })
</script>

{#snippet screen(user: AccountProfile)}
  <UploadPanel {uploads} />
  {#if route.name === 'account'}
    <LazyView part={accountScreen}>{#snippet children(AccountScreen)}<AccountScreen {api} {user} {davOn} {chatOn} {calendarsOn} {install} onSessionChanged={refresh} />{/snippet}</LazyView>
  {:else if route.name === 'calendars' && calendarsOn}
    <LazyView part={calendarsScreen}>{#snippet children(CalendarsScreen)}<CalendarsScreen {api} userName={user.userName} />{/snippet}</LazyView>
  {:else if route.name === 'admin' && !user.isAdministrator}
    <p>{t('app.admin.only')}</p>
  {:else if route.name === 'admin' && !user.secondFactorUsed}
    <section class="card">
      <h2>{t('app.nav.administration')}</h2>
      <p>{t('app.admin.second-factor')}</p>
      <p>{t('app.admin.no-second-factor')} <a href="#/account">{t('app.admin.account-page')}</a></p>
    </section>
  {:else if route.name === 'admin'}
    <LazyView part={adminScreen}>{#snippet children(AdminScreen)}<AdminScreen {api} />{/snippet}</LazyView>
  {:else if route.name === 'shared'}
    <LazyView part={sharedScreen}>{#snippet children(SharedScreen)}<SharedScreen {api} />{/snippet}</LazyView>
  {:else if route.name === 'links'}
    <LazyView part={publicLinksScreen}>{#snippet children(PublicLinksScreen)}<PublicLinksScreen {api} />{/snippet}</LazyView>
  {:else if route.name === 'trash'}
    <LazyView part={trashScreen}>{#snippet children(TrashScreen)}<TrashScreen {api} />{/snippet}</LazyView>
  {:else if route.name === 'activity'}
    <LazyView part={activityScreen}>{#snippet children(ActivityScreen)}<ActivityScreen {api} onRead={() => (activityUnread = 0)} />{/snippet}</LazyView>
  {:else if route.name === 'search'}
    {@const query = route.query}
    <LazyView part={searchScreen}>{#snippet children(SearchScreen)}<SearchScreen {api} {query} />{/snippet}</LazyView>
  {:else if route.name === 'chat' && chatOn}
    {@const conversation = route.conversation}
    <LazyView part={chatScreen}>{#snippet children(ChatScreen)}<ChatScreen {chat} {conversation} error={chatError} />{/snippet}</LazyView>
  {:else if route.name === 'not-found' || route.name === 'calendars' || route.name === 'chat'}
    <p>{t('app.not-found')} <a href="#/">{t('app.back-to-files')}</a></p>
  {:else}
    <FilesScreen {api} {uploads} {player} path={route.name === 'files' ? route.path : ''} share={route.name === 'files' ? route.share : undefined} />
  {/if}
{/snippet}

{#snippet readinessFooter()}
  <footer>
    <p role="status" data-testid="server-readiness" data-state={readiness} class="readiness"><span class="dot" aria-hidden="true"></span>{t(labels[readiness])}</p>
  </footer>
{/snippet}

{#if session?.user && route.name !== 'link'}
  {@const user = session.user}
  <div class="shell">
    {#if drawerModal}
      <div class="backdrop" aria-hidden="true" onclick={() => closeDrawer(true)}></div>
    {/if}
    <!-- On a phone the side bar is a drawer: a modal dialog that keeps the focus until it closes. -->
    <div
      class="side"
      id="side-bar"
      data-open={drawerOpen}
      bind:this={drawer}
      role={drawerModal ? 'dialog' : undefined}
      aria-modal={drawerModal ? 'true' : undefined}
      aria-label={drawerModal ? t('app.nav.menu') : undefined}
      onkeydown={drawerKeydown}
    >
      <div class="side-content">
        <button type="button" class="icon close-drawer" onclick={() => closeDrawer(true)} aria-label={t('app.nav.close')} title={t('app.nav.close')}><Icon name="close" /></button>
        <SideBar {section} {chatOn} chatUnread={chat.unread} {activityUnread} {calendarsOn} isAdministrator={user.isAdministrator} {storage} />
      </div>
    </div>
    <div class="page" inert={drawerModal}>
      <header>
        <button type="button" class="icon open-drawer" bind:this={drawerButton} onclick={openDrawer} aria-label={t('app.nav.open')} title={t('app.nav.open')} aria-expanded={drawerOpen} aria-controls="side-bar"><Icon name="menu" /></button>
        <form class="search" role="search" onsubmit={searchFor}>
          <Icon name="search" size={16} />
          <input type="search" name="q" bind:value={searchText} placeholder={t('search.placeholder')} aria-label={t('search.label')} maxlength="255" />
        </form>
        <a class="button icon bell" href="#/activity" aria-current={section === 'activity' ? 'page' : undefined} aria-label={activityUnread > 0 ? tn('app.nav.activity-unread', activityUnread) : t('app.nav.activity')} title={t('app.nav.activity')}>
          <Icon name="activity" />
          {#if activityUnread > 0}<span class="dot-count" aria-hidden="true"></span>{/if}
        </a>
        <AccountMenu {user} {calendarsOn} onSignOut={() => unsavedText.leave(signOut)} />
      </header>
      <main>
        {#if endedUnsaved}
          <p class="error" role="alert">{t('app.session-ended-unsaved')}</p>
        {/if}
        {#if loadError}
          <p class="error" role="alert">{loadError}</p>
          <button type="button" onclick={refresh}>{t('app.try-again')}</button>
        {:else}
          {@render screen(user)}
        {/if}
      </main>
      {@render readinessFooter()}
      <PlayerBar {player} />
    </div>
  </div>
{:else}
  <header class="visitor">
    <h1>
      <!-- An account link takes its token out of the address without a change of page, so the logo sets the page itself. -->
      <a href="#/" onclick={() => (route = { name: 'home' })}><Icon name="logo" size={24} />Tidhold</a>
    </h1>
  </header>
  <main>
    {#if loadError}
      <p class="error" role="alert">{loadError}</p>
      <button type="button" onclick={refresh}>{t('app.try-again')}</button>
    {:else if session === null}
      <p class="muted">{t('app.loading')}</p>
    {:else if route.name === 'link'}
      {@const token = route.token}
      <div class="narrow"><LazyView part={linkScreen}>{#snippet children(LinkScreen)}{#key token}<LinkScreen {api} {token} />{/key}{/snippet}</LazyView></div>
    {:else if session.setupRequired}
      <div class="narrow"><LazyView part={setupScreen}>{#snippet children(SetupScreen)}<SetupScreen {api} onDone={signedIn} />{/snippet}</LazyView></div>
    {:else}
      <div class="narrow"><SignInScreen {api} onSignedIn={signedIn} /></div>
    {/if}
  </main>
  {@render readinessFooter()}
{/if}

<QuestionDialog pending={unsavedText.questions} />

<style>
  /* Signed in: the side bar on the left, the top bar and the screen on the right (T41). */
  .shell {
    --side-width: 248px;
    display: grid;
    grid-template-columns: var(--side-width) minmax(0, 1fr);
    min-height: 100vh;
  }

  /* The column runs the whole height of the page. Its content stays in sight while the page scrolls. */
  .side {
    background: var(--surface);
    border-right: 1px solid var(--border);
  }

  .side-content {
    position: sticky;
    top: 0;
    display: flex;
    flex-direction: column;
    height: 100vh;
    box-sizing: border-box;
    padding: 16px 12px;
    overflow-y: auto;
  }

  .page {
    display: flex;
    flex-direction: column;
    min-width: 0;
  }

  header {
    position: sticky;
    top: 0;
    z-index: 30;
    display: flex;
    align-items: center;
    gap: 8px;
    min-height: 56px;
    box-sizing: border-box;
    padding: 8px 24px;
    background: var(--surface);
    border-bottom: 1px solid var(--border);
  }

  header.visitor {
    position: static;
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

  .search {
    display: flex;
    flex: 1;
    align-items: center;
    gap: 8px;
    max-width: 420px;
    min-width: 0;
    margin-right: auto;
    padding-left: 12px;
    border: 1px solid var(--border);
    border-radius: var(--radius-control);
    background: var(--sunken);
    color: var(--muted);
  }

  .search:focus-within {
    border-color: var(--accent);
    background: var(--surface);
  }

  .search input {
    flex: 1;
    min-width: 0;
    min-height: 36px;
    padding: 0 12px 0 0;
    border: none;
    background: transparent;
    box-shadow: none;
  }

  .search input:focus {
    outline: none;
  }

  /* The drawer's own buttons and the bell exist for phones, where the side bar is out of sight. */
  .open-drawer,
  .close-drawer,
  .bell {
    display: none;
  }

  .bell {
    position: relative;
  }

  .dot-count {
    position: absolute;
    top: 6px;
    right: 6px;
    width: 8px;
    height: 8px;
    border-radius: 4px;
    background: var(--accent);
  }

  .bell[aria-current='page'] {
    background: var(--accent-soft);
  }

  main,
  footer {
    width: 100%;
    max-width: 1120px;
    box-sizing: border-box;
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

  .backdrop {
    position: fixed;
    inset: 0;
    z-index: 44;
    background: rgb(0 0 0 / 32%);
  }

  @media (max-width: 48rem) {
    .shell {
      --side-width: 0px;
      display: block;
    }

    .side {
      display: none;
    }

    .side[data-open='true'] {
      position: fixed;
      inset: 0 auto 0 0;
      z-index: 45;
      display: block;
      width: min(288px, 85vw);
      border-right-color: var(--border-strong);
      box-shadow: 4px 0 24px rgb(0 0 0 / 16%);
    }

    .side-content {
      height: 100%;
      padding-top: 8px;
    }

    .open-drawer,
    .bell {
      display: inline-flex;
    }

    .close-drawer {
      display: inline-flex;
      align-self: flex-end;
    }

    header {
      padding: 8px 12px;
    }
  }

  @media (max-width: 40rem) {
    main,
    footer {
      padding: 20px 12px 0;
    }

    footer {
      padding-bottom: 16px;
    }
  }
</style>
