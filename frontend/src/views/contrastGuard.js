// Makes sure every card, box, field or button can be told apart from what is behind it: in every theme each one gets
// a visible edge (cx-edge), and in the dark themes one too close in colour to its background also gets a lighter
// fill (cx-lift).
//
// Colours are chosen per stylesheet, and in the dark themes a surface sometimes ends up within a shade of its
// background (a dialog on a dimmed page, a box inside a card). Rather than hunting each one down, this looks at the
// page as it is drawn: for every element with its own background colour it works out the colour actually behind it
// (through any see-through layers) and, when the two are too close to tell apart, marks it `cx-lift`. The class
// (contrast.css) gives it a visible edge and a slightly lighter fill. New content (pages, dialogs, menus) is checked
// as it appears. In the light theme nothing gets the lighter fill.

const LIFT = 'cx-lift'
const EDGE = 'cx-edge'
const EDGE_MIN = { width: 24, height: 18 } // chips and small buttons count; icons and dots do not
const MIN_RATIO = 1.18 // luminance contrast below which two surfaces look the same
const MIN_SIZE = 28 // px: smaller elements (icons, dots) are left alone

const dark = () => /^(dark|night)$/.test(document.documentElement.dataset.theme || '')

// "rgb(1, 2, 3)" / "rgba(1, 2, 3, 0.5)" / "color(srgb …)" → [r, g, b, a] with r, g, b in 0–255; null if unknown.
export function parseColor(value) {
  if (!value || value === 'transparent') return [0, 0, 0, 0]
  let m = value.match(/^rgba?\(([^)]+)\)$/)
  if (m) {
    const parts = m[1].split(/[\s,/]+/).filter(Boolean).map(Number)
    return [parts[0], parts[1], parts[2], parts.length > 3 ? parts[3] : 1]
  }
  m = value.match(/^color\(srgb ([^)]+)\)$/)
  if (m) {
    const parts = m[1].split(/[\s/]+/).filter(Boolean).map(Number)
    return [parts[0] * 255, parts[1] * 255, parts[2] * 255, parts.length > 3 ? parts[3] : 1]
  }
  return null
}

// `top` painted over the opaque colour `under`.
export const over = (top, under) => {
  const a = top[3]
  return [top[0] * a + under[0] * (1 - a), top[1] * a + under[1] * (1 - a), top[2] * a + under[2] * (1 - a), 1]
}

const channel = (v) => { const c = v / 255; return c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4 }
export const luminance = ([r, g, b]) => 0.2126 * channel(r) + 0.7152 * channel(g) + 0.0722 * channel(b)
export const contrast = (a, b) => { const x = luminance(a), y = luminance(b); return (Math.max(x, y) + 0.05) / (Math.min(x, y) + 0.05) }

// The opaque colour drawn behind `el`: its ancestors' backgrounds layered from the page up. `cache` (one per scan)
// remembers each ancestor's result, so a page is walked once, not once per element.
function behind(el, styles, cache) {
  const chain = []
  for (let node = el.parentElement; node; node = node.parentElement) {
    if (cache.has(node)) { chain.push({ solid: cache.get(node) }); break }
    const bg = parseColor(styles(node).backgroundColor)
    chain.push({ node, bg })
    if (bg && bg[3] >= 1) break
  }
  let color = parseColor(styles(document.documentElement).backgroundColor) || [0, 0, 0, 1]
  if (color[3] < 1) color = over(color, [0, 0, 0, 1])
  for (let i = chain.length - 1; i >= 0; i--) {
    const step = chain[i]
    if (step.solid) { color = step.solid; continue }
    if (step.bg && step.bg[3] > 0) color = over(step.bg, color)
    cache.set(step.node, color)
  }
  return color
}

// Every component gets a border (all themes): an element with its own background — card, box, field, button, chip —
// that has no visible border of its own is marked `cx-edge`, which draws a thin line round it. Full-width bars,
// photos and maps are left alone, and so is anything that already has a clear border.
export function needsEdge(el, styles = (n) => getComputedStyle(n)) {
  const style = styles(el)
  if (style.display === 'inline' || style.display === 'contents' || style.visibility === 'hidden') return false
  if (el.classList?.contains('cx-noedge')) return false
  const own = parseColor(style.backgroundColor)
  const gradient = /gradient/.test(style.backgroundImage || '')
  if (!gradient && (!own || own[3] < 0.35)) return false
  if (style.backgroundImage && style.backgroundImage !== 'none' && !gradient) return false // photos, maps
  const box = el.getBoundingClientRect()
  if (box.width < EDGE_MIN.width || box.height < EDGE_MIN.height) return false
  if (box.width >= Math.min(window.innerWidth, document.documentElement.clientWidth || Infinity) - 8) return false
  const sides = ['Top', 'Right', 'Bottom', 'Left'].filter((side) => {
    const width = parseFloat(style[`border${side}Width`]) || 0
    const color = parseColor(style[`border${side}Color`])
    return width >= 1 && style[`border${side}Style`] !== 'none' && color && color[3] >= 0.25
  })
  return sides.length < 4
}

// Should this element also get a lighter fill? Only real surfaces: big enough, with their own background colour.
export function needsLift(el, styles = (n) => getComputedStyle(n), cache = new Map()) {
  const style = styles(el)
  if (style.display === 'inline' || style.visibility === 'hidden') return false
  const own = parseColor(style.backgroundColor)
  if (!own || own[3] < 0.35) return false
  if (style.backgroundImage && style.backgroundImage !== 'none' && !/gradient/.test(style.backgroundImage)) return false // photos, maps
  const box = el.getBoundingClientRect()
  if (box.width < MIN_SIZE || box.height < MIN_SIZE) return false
  // Full-width bars (header, tab bar, page sections) already have their own dividing lines.
  if (box.width >= Math.min(window.innerWidth, document.documentElement.clientWidth || Infinity) - 8) return false
  const back = behind(el, styles, cache)
  const ratio = contrast(over(own, back), back)
  if (ratio >= MIN_RATIO) return false
  // Exactly the colour behind it: a layout wrapper meant to be seamless, unless it is a rounded card or a field.
  if (ratio < 1.005) return parseFloat(style.borderTopLeftRadius) >= 6
  return true
}

// Marks (or unmarks) every surface under `root`.
export function scan(root = document.body) {
  if (!root) return 0
  const on = dark()
  let marked = 0
  const memo = new Map()
  const cache = new Map()
  const styles = (n) => { let s = memo.get(n); if (!s) { s = getComputedStyle(n); memo.set(n, s) } return s }
  const els = root.querySelectorAll ? [root, ...root.querySelectorAll('*')] : []
  // Check without our own mark, so a surface fixed elsewhere is not kept lifted for no reason.
  for (const el of els) {
    if (!(el instanceof HTMLElement) || el.closest('svg, canvas, video, img, .leaflet-container, .gm-style')) continue
    const lift = on && needsLift(el, styles, cache)
    if (lift !== el.classList.contains(LIFT)) el.classList.toggle(LIFT, lift)
    // The edge is judged without our own outline (an outline is not a border, so it never counts as one).
    const edge = needsEdge(el, styles)
    if (edge !== el.classList.contains(EDGE)) el.classList.toggle(EDGE, edge)
    if (lift || edge) marked++
  }
  return marked
}

// Keeps the page checked: once now, again whenever the theme changes or content is added (batched, when idle).
export function startContrastGuard() {
  if (typeof window === 'undefined' || typeof MutationObserver === 'undefined') return () => {}
  let queued = null
  const pending = new Set()
  const idle = window.requestIdleCallback || ((fn) => window.setTimeout(fn, 120))
  const flush = () => {
    queued = null
    const roots = pending.has(document.body) ? [document.body] : [...pending]
    pending.clear()
    for (const root of roots) if (root.isConnected) scan(root)
  }
  const queue = (root) => { pending.add(root); if (!queued) queued = idle(flush, { timeout: 400 }) }

  const content = new MutationObserver((records) => {
    for (const r of records) {
      if (r.type === 'attributes') { queue(r.target); continue }
      for (const node of r.addedNodes) if (node.nodeType === 1) queue(node)
    }
  })
  content.observe(document.body, { childList: true, subtree: true, attributes: true, attributeFilter: ['class'] })
  const theme = new MutationObserver(() => queue(document.body))
  theme.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] })
  queue(document.body)
  return () => { content.disconnect(); theme.disconnect() }
}
