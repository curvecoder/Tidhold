/** The part of the browser that registers service workers, missing in old browsers and on pages without HTTPS. */
export interface WorkerContainer {
  readonly serviceWorker?: { register(url: string, options: RegistrationOptions): Promise<unknown> }
}

/**
 * Registers the worker that keeps the application shell (ADR 0035). The development server rebuilds files under the same
 * names, so a worker there would serve stale code: only a release build registers it.
 */
export async function registerShellWorker(container: WorkerContainer, development: boolean): Promise<boolean> {
  if (development || container.serviceWorker === undefined) {
    return false
  }

  try {
    // updateViaCache 'none' makes the browser fetch the worker past its cache, so a new release replaces it at the next visit.
    await container.serviceWorker.register('/sw.js', { scope: '/', updateViaCache: 'none' })
    return true
  } catch (error) {
    // Without the worker the app still works. It only opens slower and shows the browser's own page when offline.
    console.warn('The offline worker could not be registered.', error)
    return false
  }
}

/**
 * Deletes every cache of the origin at sign-out. The worker keeps only the shell, the same for everyone, so this is a
 * second guard in case a later change ever stored something private. Every cache of the origin belongs to Tidhold.
 */
export async function clearOwnCaches(storage: Pick<CacheStorage, 'keys' | 'delete'> | undefined): Promise<void> {
  if (storage === undefined) {
    return
  }

  const names = await storage.keys()
  await Promise.all(names.map((name) => storage.delete(name)))
}
