/// <reference types="vitest/config" />
import { fileURLToPath, URL } from 'node:url'
import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { defineConfig, loadEnv } from 'vite'

// https://vite.dev/config/
export default defineConfig(({ mode }) => {
  // Server-side only (no VITE_ prefix): never exposed to the browser bundle.
  const env = loadEnv(mode, process.cwd(), '')
  const apiTarget = env.ADMINFLOW_API_PROXY_TARGET || 'https://localhost:7083'

  return {
    plugins: [react(), tailwindcss()],
    resolve: {
      alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) },
    },
    server: {
      host: 'localhost',
      port: 5173,
      strictPort: true,
      // Test runs write thousands of report files; the dev server has no reason to watch them.
      watch: { ignored: ['**/coverage/**', '**/test-results/**', '**/playwright-report/**', '**/blob-report/**'] },
      // The browser talks to http://localhost:5173/api/... (same origin); Vite forwards to the API.
      // Same origin is required: the refresh cookie is SameSite=Strict, and http://localhost:5173 →
      // https://localhost:7083 would be cross-site (different scheme). See docs/frontend-architecture.md.
      proxy: {
        '/api': {
          target: apiTarget,
          // Keep TLS validation ON. `npm run dev` starts Node with --use-system-ca so the trusted
          // ASP.NET Core development certificate is accepted (dotnet dev-certs https --trust).
          secure: true,
          changeOrigin: true,
        },
      },
    },
    build: {
      rolldownOptions: {
        output: {
          // Long-lived vendor chunks: they change rarely, so browsers keep them cached across deploys.
          codeSplitting: {
            groups: [
              { name: 'vendor-react', test: /node_modules[\\/](react|react-dom|react-router|react-router-dom|scheduler)[\\/]/ },
              { name: 'vendor-data', test: /node_modules[\\/](@tanstack|axios)[\\/]/ },
              { name: 'vendor-forms', test: /node_modules[\\/](zod|react-hook-form|@hookform)[\\/]/ },
              { name: 'vendor-charts', test: /node_modules[\\/](recharts|d3-[^\\/]+|victory-vendor|es-toolkit|immer|@reduxjs|react-redux|reselect|redux|decimal\.js-light)[\\/]/ },
            ],
          },
        },
      },
    },
    preview: {
      host: 'localhost',
      port: 4173,
      strictPort: true,
    },
    test: {
      environment: 'jsdom',
      globals: false,
      setupFiles: ['./src/test/setup.ts'],
      css: false,
      restoreMocks: true,
      // Playwright specs live in e2e/ and run in a real browser, not in Vitest.
      exclude: ['**/node_modules/**', '**/dist/**', 'e2e/**'],
      coverage: {
        provider: 'v8',
        reporter: ['text-summary', 'text', 'html', 'json-summary'],
        reportsDirectory: './coverage',
        include: ['src/**/*.{ts,tsx}'],
        exclude: ['src/test/**', 'src/**/*.test.{ts,tsx}', 'src/main.tsx', 'src/vite-env.d.ts', 'src/**/*.d.ts'],
      },
    },
  }
})
