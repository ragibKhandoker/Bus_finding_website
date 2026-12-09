import React, { Suspense, lazy, useLayoutEffect } from 'react'
import { createRoot } from 'react-dom/client'
// The first screen's stylesheets; the rest follow once it is drawn (views/styles/fullStyles.js).
import './views/styles/critical.js'
import { loadFullStyles } from './views/styles/fullStyles'
import { whenPageShown } from './models/pageShown'
import { App } from './views/App'
import { PageErrorBoundary } from './views/components/PageErrorBoundary'
// Styled pop-ups for native date and select fields: not needed for the first screen, so it downloads afterwards.
const NativeControlsEnhancer = lazy(() => import('./views/components/NativeControlsEnhancer').then((module) => ({ default: module.NativeControlsEnhancer })))
import { CursorTrail } from './views/components/CursorTrail'
import { getLang, loadBangla } from './models/i18n'
import { startContrastGuard } from './views/contrastGuard'
import { reloadForNewVersion } from './models/staleBuild'

// Vite reports a code file that failed to load (usually: a new version went live while this tab was open).
window.addEventListener('vite:preloadError', (event) => { if (reloadForNewVersion()) event.preventDefault() })

// Hides the splash screen from index.html once the app is on screen. A splash that has only just appeared stays
// up until it has shown for SPLASH_MIN_MS, so the opening animation plays through instead of flickering, then
// fades out (SPLASH_FADE_MS, matching the transition in index.html) and is removed. A splash that never appeared
// (a quick reload) is removed in the same commit that draws the app, so the first frame is the page itself.
const SPLASH_MIN_MS = 3000
const SPLASH_FADE_MS = 700
function SplashRemover() {
  useLayoutEffect(() => {
    const splash = document.getElementById('splash')
    if (!splash) return
    if (!splash.classList.contains('splash-show')) {
      performance.mark?.('sc:splash-hidden') // shows in performance tools (Lighthouse "User Timing marks")
      splash.remove()
      return
    }
    const shownFor = performance.now() - (window.__scSplashShownAt ?? 0)
    setTimeout(() => {
      performance.mark?.('sc:splash-hidden')
      splash.classList.add('splash-hide')
      setTimeout(() => splash.remove(), SPLASH_FADE_MS)
    }, Math.max(0, SPLASH_MIN_MS - shownFor))
  }, [])
  return null
}

// In the built site the stylesheet loads in the background (see vite.config.js) while the splash shows. Resolves
// once it has loaded (or failed), so the app is never drawn unstyled. In development there is no such link.
function stylesReady() {
  performance.mark?.('sc:script-start')
  const link = document.getElementById('app-css')
  if (!link || link.media === 'all' || link.sheet?.cssRules?.length) return Promise.resolve()
  return new Promise((resolve) => {
    link.addEventListener('load', resolve, { once: true })
    link.addEventListener('error', resolve, { once: true })
  })
}

function render() {
  performance.mark?.('sc:render')
  // The outer boundary covers the header and footer too, so nothing can leave a blank white screen.
  createRoot(document.getElementById('root')).render(<React.StrictMode>
    <PageErrorBoundary onHome={() => window.location.assign('/')}><App /><Suspense fallback={null}><NativeControlsEnhancer /></Suspense><CursorTrail /></PageErrorBoundary>
    <SplashRemover />
  </React.StrictMode>)
  // Start at the top once the app has drawn, in case anything moved the page while it loaded.
  requestAnimationFrame(() => requestAnimationFrame(() => window.scrollTo(0, 0)))
  // The other pages' styles, once the first page is on screen; then, in the dark themes, every surface is checked
  // so none blends into what is behind it (contrastGuard.js).
  whenPageShown().then(loadFullStyles).then(startContrastGuard)
}

// Bangla readers get the Bangla text before the first render, so the page never flashes in English. Everyone else
// sees the page first; the Bangla text then loads on their first tap, click or key press, well before they can type
// a Bangla place name or start a voice search, and without slowing the page while it is still loading.
if (getLang() === 'bn') Promise.all([loadBangla().catch(() => {}), stylesReady()]).then(render)
else {
  stylesReady().then(render)
  const events = ['pointerdown', 'keydown', 'touchstart', 'focusin']
  const onFirstUse = () => { events.forEach((name) => window.removeEventListener(name, onFirstUse, true)); loadBangla().catch(() => {}) }
  events.forEach((name) => window.addEventListener(name, onFirstUse, { capture: true, passive: true }))
}
