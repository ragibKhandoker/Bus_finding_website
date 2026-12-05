// A tab opened before a new version of the site went live still runs the old code. When it then opens another page,
// it asks for that page's file under its old name, which no longer exists, and the page "could not be shown".
// The cure is a reload: the tab then runs the new version. To never loop, a tab reloads for this at most once a minute.
const KEY = 'sc_stale_reload_at'
const WAIT_MS = 60_000

// True when the error means a code file of the site could not be loaded (old name after a deploy, or offline).
export function isStaleBuildError(error) {
  const text = String(error?.message || error || '')
  return /dynamically imported module|Importing a module script failed|error loading dynamically imported|Failed to fetch module|ChunkLoadError|Loading (CSS )?chunk|Unable to preload CSS/i.test(text)
}

// Reloads the page once for such an error. Returns true when a reload has started (the caller shows nothing more).
export function reloadForNewVersion() {
  if (typeof window === 'undefined') return false
  let last = 0
  try { last = Number(sessionStorage.getItem(KEY)) || 0 } catch { /* private mode */ }
  if (Date.now() - last < WAIT_MS) return false
  try { sessionStorage.setItem(KEY, String(Date.now())) } catch { /* private mode */ }
  window.location.reload()
  return true
}
