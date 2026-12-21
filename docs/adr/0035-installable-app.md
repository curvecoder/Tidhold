# ADR 0035: Installable app with a service worker that keeps the shell only

**Date**: 2026-12-21
**Status**: accepted
**Deciders**: maintainer, Claude

## Context

Families open Tidhold mostly on phones, to see and send photos. In a browser tab it is one bookmark among others, opens
with the address bar, and shows the browser's own error page when the server cannot be reached. Phones install a web app
on the home screen when the site has a manifest and, on Android, a service worker. A service worker sees every request
of the origin and can answer from its own cache. Kept carelessly, that cache would leave someone's files, listings and
photos on a phone after they sign out, which a shared family phone must never do.

## Decision

- **Manifest**: `/manifest.webmanifest`, served by the server as a static file of the interface with the type
  `application/manifest+json` and without sign-in. Name Tidhold, `start_url` and `scope` `/`, display `standalone`,
  colours of the light theme (ADR 0015), icons of 192 and 512 pixels and a maskable one. The PNG icons are drawn once
  from the logo by `scripts/Render-AppIcons.ps1` and committed, so the build needs no browser.
- **Service worker**: `/sw.js`, built by Vite from `web/src/worker/sw.ts` as one classic script at the root, so its scope
  is the whole origin without `Service-Worker-Allowed`. It is registered after the page has loaded, in release builds
  only. The server sends it with `no-cache` like every file outside `assets`, and the page registers it with
  `updateViaCache: 'none'`.
- **What it keeps**: the application shell only, which is the same for every visitor: the page, the hashed files of
  `assets`, the icons, the manifest and the favicon. The decision is an allow-list (`web/src/worker/policy.ts`, tested):
  anything else goes to the network untouched, never through the cache. That covers `/api` (listings, file content,
  media, thumbnails), `/dav` and `/dav-shares`, public links under `/s`, health checks and the worker itself, and any
  route added later. Within the allow-list, an answer is stored only if it is a full answer of the origin without
  redirection and its `Cache-Control` holds neither `no-store` nor `private`. Sign-out deletes every cache of the origin
  as a second guard.
- **Strategies**: the page from the network first, so a new release is seen at once, with the kept copy only when no
  answer comes back. The app then opens and says that the server cannot be reached. Shell files from the cache first:
  their names, or the release cache that holds them, change with each release.
- **Updates**: the build writes into the worker the list of the shell's files and a hash of their names and of the
  public files. Any change gives a new worker, which installs its own cache (`tidhold-shell-<hash>`), takes over at once
  (`skipWaiting`, `clients.claim`) and deletes the caches of earlier releases.
- **Content security policy**: unchanged. `worker-src` and `manifest-src` fall back to `default-src 'self'`, and a test
  checks that the policy still names no other source and no `unsafe-` keyword.
- **Phones**: the files screen has an **Upload photos** button on touch screens, a file input with
  `accept="image/*,video/*"` that opens the gallery or the camera. The account page offers **Install the app** when the
  browser fires `beforeinstallprompt`, and on iPhone and iPad, which fire nothing, the steps through the Share menu. Both
  disappear once the app runs installed.
- **Automatic photo backup** stays with WebDAV apps and app passwords (ADR 0027), described in
  `docs/guides/photo-backup.md`.

## Alternatives Considered

### Web Share Target (share photos from the phone's gallery into Tidhold)

- **Pros**: Tidhold would appear in the phone's share sheet.
- **Cons**: the shared files arrive as a POST that the service worker must take, keep until the page opens, and upload
  with the session and the anti-forgery token. Only Chromium on Android supports it, and the files would sit in the
  worker's storage in the meantime, the very thing this decision keeps out.
- **Why not now**: deferred. The **Upload photos** button covers sending by hand, and a WebDAV app covers the automatic
  backup.

### A library such as Workbox

- **Pros**: tested strategies, precaching from the build manifest.
- **Cons**: a dependency for about a hundred lines, with defaults that cache more than the shell unless each route is
  configured.
- **Why not**: the allow-list is shorter to read and to test than a configuration that has to exclude private routes.

### Cache files and listings for offline browsing

- **Pros**: photos seen without a connection.
- **Cons**: private data left on the device after sign-out, stale listings, storage counted against the phone.
- **Why not**: privacy on shared devices comes first. Offline copies are the job of a sync app.

## Consequences

### Positive

- Tidhold installs on Android and iOS, opens from the home screen in its own window, and opens fast because the shell
  comes from the phone.
- Without a connection the app opens and says the server cannot be reached, instead of the browser's error page.
- A phone keeps no file, listing or answer of the API, during the session or after it.

### Negative

- Nothing can be browsed offline.
- Installation cannot be tested end to end without a phone: the tests check the manifest, the worker's cache and the
  phone controls in an emulated phone browser.

### Risks

- A later route that serves private data under `/assets` or `/icons` would be cached. Those folders hold built and
  public files only, and the server serves them before authorization (ADR 0001).
- An old page still open after an update asks for files of its release that the server no longer has. That was already
  the case without a worker, and a reload fixes it.
