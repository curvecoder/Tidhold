<script lang="ts">
  import { onMount } from 'svelte'
  import { fetchReadiness, type Readiness } from './lib/readiness'

  const labels: Record<Readiness | 'checking', string> = {
    checking: 'Checking the server…',
    ready: 'Server ready',
    'not-ready': 'Server not ready',
    unreachable: 'Server unreachable',
  }

  let readiness = $state<Readiness | 'checking'>('checking')

  onMount(() => {
    const controller = new AbortController()
    fetchReadiness(fetch, controller.signal).then(
      (state) => (readiness = state),
      (error: unknown) => {
        if (!controller.signal.aborted) {
          throw error
        }
      },
    )
    return () => controller.abort()
  })
</script>

<main>
  <h1>Tidhold</h1>
  <p role="status" data-testid="server-readiness" data-state={readiness}>{labels[readiness]}</p>
</main>

<style>
  main {
    max-width: 40rem;
    margin: 4rem auto;
    padding: 0 1rem;
  }
</style>
