import React, { useLayoutEffect } from 'react'
import { createRoot } from 'react-dom/client'
// All stylesheets first, in their fixed order (pages themselves load on demand).
import './views/styles/index.js'
import { App } from './views/App'
import { PageErrorBoundary } from './views/components/PageErrorBoundary'
import { NativeControlsEnhancer } from './views/components/NativeControlsEnhancer'
import { CursorTrail } from './views/components/CursorTrail'
import { getLang, loadBangla } from './models/i18n'

// Removes the splash screen from index.html in the same commit that puts the app on screen (a layout effect runs
// before the browser paints), so the first frame people see is the page itself. The splash used to fade out over
// half a second after the app had drawn, hiding the finished page (and its main photo) the whole time.
function SplashRemover() {
  useLayoutEffect(() => {
    performance.mark?.('sc:splash-hidden') // shows in performance tools (Lighthouse "User Timing marks")
    document.getElementById('splash')?.remove()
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
    <PageErrorBoundary onHome={() => window.location.assign('/')}><App /><NativeControlsEnhancer /><CursorTrail /></PageErrorBoundary>
    <SplashRemover />
  </React.StrictMode>)
  // Start at the top once the app has drawn, in case anything moved the page while it loaded.
  requestAnimationFrame(() => requestAnimationFrame(() => window.scrollTo(0, 0)))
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
