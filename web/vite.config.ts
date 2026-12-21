import { createHash } from 'node:crypto'
import { readdirSync, readFileSync } from 'node:fs'
import { homedir } from 'node:os'
import { join } from 'node:path'
import { svelte } from '@sveltejs/vite-plugin-svelte'
import type { Plugin } from 'vite'
import { defineConfig } from 'vitest/config'

// Regenerable outputs stay outside the synchronized source folder (charter 1.1).
const artifactsRoot =
  process.env.ARTIFACTS_ROOT ??
  (process.platform === 'win32' ? 'D:\\Claude\\Temp' : join(homedir(), 'Claude', 'Temp'))

const workerFile = 'sw.js'

// Files of the public folder that belong to the application shell, kept by the worker with the built ones (ADR 0035).
// Code-point order, not the locale's: the release hash must be the same on every build machine.
function ordinal(left: string, right: string): number {
  if (left === right) {
    return 0
  }

  return left < right ? -1 : 1
}

function publicShellFiles(): string[] {
  const icons = readdirSync(join(import.meta.dirname, 'public', 'icons')).map((name) => `icons/${name}`)
  return ['manifest.webmanifest', 'favicon.svg', ...icons].sort(ordinal)
}

/**
 * Writes into the worker the list of the shell's files and a hash of them. Built names carry a hash of their content and
 * public files are read, so any change gives a new worker, which the browser installs in place of the old one.
 */
function shellWorker(): Plugin {
  return {
    name: 'tidhold-shell-worker',
    apply: 'build',
    generateBundle(_options, bundle) {
      const worker = bundle[workerFile]
      if (worker?.type !== 'chunk' || worker.imports.length > 0) {
        this.error(`${workerFile} must be built as one script without imports, as a classic service worker.`)
      }

      const built = Object.keys(bundle).filter((name) => name !== workerFile && name !== 'index.html' && !name.endsWith('.map'))
      const publicFiles = publicShellFiles()
      const hash = createHash('sha256')
      for (const name of [...built].sort(ordinal)) {
        hash.update(name)
      }

      for (const name of publicFiles) {
        hash.update(name).update(readFileSync(join(import.meta.dirname, 'public', name)))
      }

      const files = ['/', ...[...built, ...publicFiles].map((name) => `/${name}`)].join(' ')
      // Replaced inside the string literals the minifier left. Built and public names hold no quote, space or dollar sign.
      const code = worker.code
        .replace('__TIDHOLD_SHELL_VERSION__', hash.digest('hex').slice(0, 16))
        .replace('__TIDHOLD_SHELL_FILES__', files)
      if (code.includes('__TIDHOLD_SHELL_')) {
        this.error(`The shell placeholders of ${workerFile} were not replaced.`)
      }

      worker.code = code
    },
  }
}

export default defineConfig({
  plugins: [svelte(), shellWorker()],
  build: {
    // The .NET server serves the compiled interface from its wwwroot folder (ADR 0001).
    outDir: '../src/Tidhold.Server/wwwroot',
    emptyOutDir: true,
    rolldownOptions: {
      input: {
        index: join(import.meta.dirname, 'index.html'),
        sw: join(import.meta.dirname, 'src', 'worker', 'sw.ts'),
      },
      output: {
        // The worker keeps a fixed name at the root: its address is its identity, and its scope is the folder it is served from.
        entryFileNames: (chunk) => (chunk.name === 'sw' ? workerFile : 'assets/[name]-[hash].js'),
      },
    },
  },
  server: {
    proxy: {
      '/health': 'http://localhost:5080',
      '/api': 'http://localhost:5080',
    },
  },
  test: {
    include: ['src/**/*.test.ts'],
    coverage: {
      provider: 'v8',
      include: ['src/**/*.ts'],
      exclude: ['src/**/*.test.ts', 'src/main.ts', 'src/worker/sw.ts'],
      reporter: ['text-summary', 'lcov'],
      reportsDirectory: join(artifactsRoot, 'Tidhold', 'web-coverage'),
    },
  },
})
