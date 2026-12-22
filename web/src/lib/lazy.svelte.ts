/**
 * A part of the interface fetched the first time it is shown rather than with the first page, so that the first page
 * loads less code. One instance per part, kept at module level: once loaded, the part shows at once on every later visit.
 */
export class LazyPart<T> {
  value = $state<T | null>(null)
  failed = $state(false)
  #loading: Promise<void> | null = null

  constructor(private readonly loader: () => Promise<{ default: T }>) {}

  load(): Promise<void> {
    if (this.value !== null) {
      return Promise.resolve()
    }

    this.#loading ??= this.#fetch()
    return this.#loading
  }

  async #fetch(): Promise<void> {
    this.failed = false
    try {
      this.value = (await this.loader()).default
    } catch (error) {
      // The usual cause is a release installed while the page was open: its files replaced the ones this page names. The
      // part says so and offers to reload the page, which gets the new release.
      console.warn('A part of the interface could not be loaded.', error)
      this.failed = true
    } finally {
      this.#loading = null
    }
  }
}
