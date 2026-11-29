// Resolves once the page someone opened is actually on screen: after the browser reports its largest paint (the main
// photo or headline), or after the load event where browsers do not report that. Work that the first view does not
// need (background data, update checks) waits for it, so it never competes with the page for the network or the CPU.
let shown = null

export function whenPageShown({ fallbackMs = 2500 } = {}) {
  shown ??= new Promise((resolve) => {
    const done = () => setTimeout(resolve, 0)
    const fallback = setTimeout(done, fallbackMs)
    try {
      if (window.PerformanceObserver?.supportedEntryTypes?.includes('largest-contentful-paint')) {
        // The first largest paint after the splash has gone (main.jsx marks that moment) is the page itself.
        const observer = new PerformanceObserver((list) => {
          const splashGoneAt = performance.getEntriesByName('sc:splash-hidden')[0]?.startTime
          if (splashGoneAt === undefined) return
          if (list.getEntries().some((entry) => entry.startTime >= splashGoneAt)) { observer.disconnect(); clearTimeout(fallback); done() }
        })
        observer.observe({ type: 'largest-contentful-paint', buffered: true })
        return
      }
    } catch { /* fall through to the load event */ }
    const onLoad = () => { clearTimeout(fallback); done() }
    if (document.readyState === 'complete') onLoad()
    else window.addEventListener('load', onLoad, { once: true })
  })
  return shown
}
