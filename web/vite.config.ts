import { homedir } from 'node:os'
import { join } from 'node:path'
import { svelte } from '@sveltejs/vite-plugin-svelte'
import { defineConfig } from 'vitest/config'

// Regenerable outputs stay outside the synchronized source folder (charter 1.1).
const artifactsRoot =
  process.env.ARTIFACTS_ROOT ??
  (process.platform === 'win32' ? 'D:\\Claude\\Temp' : join(homedir(), 'Claude', 'Temp'))

export default defineConfig({
  plugins: [svelte()],
  build: {
    // The .NET server serves the compiled interface from its wwwroot folder (ADR 0001).
    outDir: '../src/Tidhold.Server/wwwroot',
    emptyOutDir: true,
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
      exclude: ['src/**/*.test.ts', 'src/main.ts'],
      reporter: ['text-summary', 'lcov'],
      reportsDirectory: join(artifactsRoot, 'Tidhold', 'web-coverage'),
    },
  },
})
