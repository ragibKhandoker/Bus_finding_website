// Loads every stylesheet (full.css) once, after the first screen has been drawn with critical.js. Pages other than
// home wait for it before they show (see lazyPage in App.jsx). In development and tests, Vite's own CSS handling loads
// the same files from index.js.
import fullStylesUrl from './full.css?url'

let loading = null

export function loadFullStyles() {
  if (import.meta.env.DEV) {
    loading ??= import('./index.js')
    return loading
  }
  loading ??= new Promise((resolve) => {
    const link = document.createElement('link')
    link.rel = 'stylesheet'
    link.href = fullStylesUrl
    link.onload = () => resolve()
    link.onerror = () => resolve()
    document.head.appendChild(link)
  })
  return loading
}
