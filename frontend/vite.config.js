import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

// `npm run share` (scripts/share.mjs) sets SMARTCOMMUTE_SHARE=1: the dev site is opened through a temporary
// https://….trycloudflare.com link on any phone, and live updates must come back through that link (port 443).
const sharing = process.env.SMARTCOMMUTE_SHARE === '1'

// Every build gets its own id. It is baked into the app (__BUILD_ID__) and written to /version.json, so an open page
// can tell when a newer version has been deployed and refresh itself (see components/UpdateBanner.jsx).
const buildId = String(Date.now())
const versionFile = {
  name: 'smartcommute-version-file',
  generateBundle() { this.emitFile({ type: 'asset', fileName: 'version.json', source: JSON.stringify({ buildId }) }) },
}

// The built stylesheet loads without holding up the first paint, so the splash screen (styled inline in index.html)
// shows at once. main.jsx waits for the stylesheet (id="app-css") before drawing the app, so the app never appears
// unstyled.
const nonBlockingCss = {
  name: 'smartcommute-non-blocking-css',
  apply: 'build',
  transformIndexHtml(html) {
    return html.replace(/<link rel="stylesheet" crossorigin href="([^"]+\.css)">/,
      `<link rel="stylesheet" crossorigin href="$1" id="app-css" media="print" onload="this.media='all'">` +
      `<noscript><link rel="stylesheet" crossorigin href="$1"></noscript>`)
  },
}

// The home page's main photo is its largest element. The browser would only find it after the app's script has run,
// so index.html asks for it straight away, with the same sizes as the <img> in HomePage.jsx so the same file is used.
const preloadHeroPhoto = {
  name: 'smartcommute-preload-hero-photo',
  apply: 'build',
  transformIndexHtml: {
    order: 'post',
    handler(html, ctx) {
      const files = Object.keys(ctx.bundle || {})
      const find = (pattern) => files.find((file) => pattern.test(file))
      const small = find(/women-bus-fleet-480-[\w-]+\.webp$/)
      const medium = find(/women-bus-fleet-720-[\w-]+\.webp$/)
      const full = find(/women-bus-fleet-(?!480-|720-)[\w-]+\.webp$/)
      if (!small || !medium || !full) return html
      const link = `<link rel="preload" as="image" href="/${full}" fetchpriority="high" ` +
        `imagesrcset="/${small} 480w, /${medium} 720w, /${full} 857w" imagesizes="(max-width: 700px) 92vw, 520px">`
      return html.replace('</head>', `    ${link}\n  </head>`)
    },
  },
}

export default defineConfig({
  plugins: [react(), versionFile, nonBlockingCss, preloadHeroPhoto],
  define: { __BUILD_ID__: JSON.stringify(buildId) },
  server: {
    // The site calls /__api/… when shared, so the phone only talks to one address; Vite forwards it to the local API.
    proxy: {
      '/__api': { target: 'http://127.0.0.1:3000', changeOrigin: true, rewrite: (path) => path.replace(/^\/__api/, '') },
    },
    ...(sharing ? { allowedHosts: ['.trycloudflare.com'], hmr: { clientPort: 443, protocol: 'wss' } } : {}),
  },
  test: {
    environment: 'jsdom',
    // Pages load on demand, so walks through several pages take longer when the whole suite runs at once.
    testTimeout: 15000,
    // The app reads the API address from this; tests stub fetch, so nothing is really sent there.
    env: { VITE_API_BASE_URL: 'http://api.test' },
    setupFiles: ['./src/testSetup.js'],
  },
})
