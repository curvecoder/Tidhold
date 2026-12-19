<script lang="ts">
  import { onMount } from 'svelte'
  import { ApiClient, describeError } from './lib/api'
  import type { SignInState } from './lib/contracts'
  import { fetchReadiness, type Readiness } from './lib/readiness'
  import { hrefOf, parseRoute, type Route } from './lib/router'
  import AccountScreen from './screens/AccountScreen.svelte'
  import AdminScreen from './screens/AdminScreen.svelte'
  import FilesScreen from './screens/FilesScreen.svelte'
  import SharedScreen from './screens/SharedScreen.svelte'
  import LinkScreen from './screens/LinkScreen.svelte'
  import SetupScreen from './screens/SetupScreen.svelte'
  import SignInScreen from './screens/SignInScreen.svelte'

  const labels: Record<Readiness | 'checking', string> = {
    checking: 'Checking the server…',
    ready: 'Server ready',
    'not-ready': 'Server not ready',
    unreachable: 'Server unreachable',
  }

  const api = new ApiClient()
  let readiness = $state<Readiness | 'checking'>('checking')
  let route = $state<Route>(parseRoute(location.hash))
  let session = $state<SignInState | null>(null)
  let loadError = $state('')

  async function refresh() {
    try {
      session = await api.state<SignInState>()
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
      controller.abort()
    }
  })
</script>

<header>
  <h1><a href="#/">Tidhold</a></h1>
  {#if session?.user}
    <nav aria-label="Main">
      <a href="#/">Files</a>
      <a href="#/shared">Shared</a>
      <a href="#/account">{session.user.displayName}</a>
      {#if session.user.isAdministrator}
        <a href="#/admin">Administration</a>
      {/if}
      <button type="button" class="secondary" onclick={signOut}>Sign out</button>
    </nav>
  {/if}
</header>

<main>
  {#if loadError}
    <p class="error" role="alert">{loadError}</p>
    <button type="button" onclick={refresh}>Try again</button>
  {:else if session === null}
    <p class="muted">Loading…</p>
  {:else if route.name === 'link'}
    <LinkScreen {api} token={route.token} />
  {:else if session.setupRequired}
    <SetupScreen {api} onDone={signedIn} />
  {:else if session.user === null}
    <SignInScreen {api} onSignedIn={signedIn} />
  {:else if route.name === 'account'}
    <AccountScreen {api} user={session.user} onSessionChanged={refresh} />
  {:else if route.name === 'admin' && !session.user.isAdministrator}
    <p>This page is for administrators.</p>
  {:else if route.name === 'admin' && !session.user.secondFactorUsed}
    <section class="card">
      <h2>Administration</h2>
      <p>Administration needs a session opened with a second factor. Sign out, then sign in with a passkey or your authenticator app.</p>
      <p>No second factor yet? Add one on <a href="#/account">your account page</a>.</p>
    </section>
  {:else if route.name === 'admin'}
    <AdminScreen {api} />
  {:else if route.name === 'shared'}
    <SharedScreen {api} />
  {:else if route.name === 'not-found'}
    <p>This page does not exist. <a href="#/">Back to the start</a></p>
  {:else}
    {#if route.name === 'home'}
      <h2>Welcome, {session.user.displayName}</h2>
    {/if}
    <FilesScreen {api} path={route.name === 'files' ? route.path : ''} share={route.name === 'files' ? route.share : undefined} />
  {/if}
</main>

<footer>
  <p role="status" data-testid="server-readiness" data-state={readiness} class="muted">{labels[readiness]}</p>
</footer>

<style>
  header {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    justify-content: space-between;
    gap: 0.75rem;
    padding: 0.75rem 1rem;
    background: var(--surface);
    border-bottom: 1px solid var(--border);
  }

  h1 {
    margin: 0;
    font-size: 1.3rem;
  }

  h1 a {
    color: inherit;
    text-decoration: none;
  }

  nav {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 0.5rem 1rem;
  }

  @media (max-width: 40rem) {
    main,
    footer {
      padding: 1rem 0.75rem 0;
    }
  }

  main,
  footer {
    max-width: 60rem;
    margin: 0 auto;
    padding: 1.5rem 1rem 0;
  }

  footer p {
    font-size: 0.85rem;
  }
</style>
