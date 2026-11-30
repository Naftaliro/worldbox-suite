import { defineConfig, type Plugin } from 'vite'
import react from '@vitejs/plugin-react'
import electron from 'vite-plugin-electron'
import { fileURLToPath } from 'url'

// What the app's page may load: its own files and nothing else. No remote scripts, styles,
// fonts or images, so a world name, mod description or anything else read from disk can't
// make the page reach out anywhere. data: and blob: images are the map previews the app draws.
// A <meta> tag because the packaged app loads the page from a file, which has no headers.
// `npm run dev` also needs Vite's inline React refresh script and its live-reload socket
export function contentSecurityPolicy(dev: boolean): string {
  return [
    "default-src 'none'",
    `script-src 'self'${dev ? " 'unsafe-inline'" : ''}`,
    "style-src 'self' 'unsafe-inline'",
    "font-src 'self'",
    "img-src 'self' data: blob:",
    `connect-src 'self'${dev ? ' ws://localhost:* http://localhost:*' : ''}`,
    "worker-src 'self' blob:",
    "frame-src 'none'",
    "object-src 'none'",
    "base-uri 'none'",
    "form-action 'none'",
  ].join('; ')
}

function csp(): Plugin {
  let dev = false
  return {
    name: 'worldbox-studio-csp',
    configResolved(config) { dev = config.command === 'serve' },
    transformIndexHtml: () => [{
      tag: 'meta',
      attrs: { 'http-equiv': 'Content-Security-Policy', content: contentSecurityPolicy(dev) },
      injectTo: 'head-prepend',
    }],
  }
}

export default defineConfig({
  // relative asset paths: the packaged app loads index.html from a file
  base: './',
  plugins: [
    csp(),
    react(),
    electron([
      {
        entry: 'electron/main.ts',
        vite: {
          build: {
            outDir: 'dist-electron',
            sourcemap: true,
            // Electron's built-in unpatched fs (no asar magic), provided at runtime
            rollupOptions: { external: ['original-fs'] },
          },
        },
      },
      {
        // the Map Editor's worker thread (opening/saving giant worlds off the main process)
        entry: 'electron/ipc/mapEditorWorker.ts',
        vite: { build: { outDir: 'dist-electron', sourcemap: true } },
        onstart() { /* not an app to start; the main process loads it when needed */ },
      },
      {
        entry: 'electron/preload.ts',
        vite: { build: { outDir: 'dist-electron', sourcemap: true } },
        onstart(options) { options.reload() },
      },
      {
        // Save Slots worker (an Electron utility process); slots.ts starts it on demand
        entry: 'electron/ipc/slotsWorker.ts',
        vite: { build: { outDir: 'dist-electron', sourcemap: true } },
        onstart() {},
      },
    ]),
  ],
  resolve: {
    alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) },
  },
  build: { outDir: 'dist' },
})
