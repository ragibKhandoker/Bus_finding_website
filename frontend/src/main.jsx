import React from 'react'
import { createRoot } from 'react-dom/client'
// All stylesheets first, in their fixed order (pages themselves load on demand).
import './views/styles/index.js'
import { App } from './views/App'
import { PageErrorBoundary } from './views/components/PageErrorBoundary'
import { NativeControlsEnhancer } from './views/components/NativeControlsEnhancer'
import { CursorTrail } from './views/components/CursorTrail'
import { getLang, loadBangla } from './models/i18n'

// Fade out the splash screen from index.html as soon as the app has drawn. It used to stay for at least 0.9 s and
// wait for the web fonts, which held back the page people came for; the fonts now swap in on their own
// (display=swap), and the splash only covers the time the app really needs to load.
function hideSplash() {
  const splash = document.getElementById('splash')
  if (!splash) return
  splash.classList.add('splash-hide')
  setTimeout(() => splash.remove(), 300)
}

// In the built site the stylesheet loads in the background (see vite.config.js) while the splash shows. Resolves
// once it has loaded (or failed), so the app is never drawn unstyled. In development there is no such link.
function stylesReady() {
  const link = document.getElementById('app-css')
  if (!link || link.media === 'all' || link.sheet?.cssRules?.length) return Promise.resolve()
  return new Promise((resolve) => {
    link.addEventListener('load', resolve, { once: true })
    link.addEventListener('error', resolve, { once: true })
  })
}

function render() {
  // The outer boundary covers the header and footer too, so nothing can leave a blank white screen.
  createRoot(document.getElementById('root')).render(<React.StrictMode>
    <PageErrorBoundary onHome={() => window.location.assign('/')}><App /><NativeControlsEnhancer /><CursorTrail /></PageErrorBoundary>
  </React.StrictMode>)
  // Start at the top once the app has drawn, in case anything moved the page while it loaded.
  requestAnimationFrame(() => requestAnimationFrame(() => { window.scrollTo(0, 0); hideSplash() }))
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
