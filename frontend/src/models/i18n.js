// Every Bangla entry: bus and stop names first, so the hand-written interface text wins where both have one.
// The Bangla text is large (about 350 KB), so it is downloaded on its own: before the first render when Bangla is the
// saved language, and in the background otherwise (main.jsx), so English visitors see the page sooner.
let bn = {}
// The English text for a Bangla entry (built with bn), for searching a place typed in Bangla.
let english = {}
let loading = null

export function loadBangla() {
  loading ??= Promise.all([import('./i18n.bn'), import('./i18n.routes.bn')]).then(([ui, routes]) => {
    bn = { ...routes.default, ...ui.default }
    english = Object.fromEntries(Object.entries(bn).map(([en, bangla]) => [bangla, en]))
  })
  return loading
}

// The interface language: 'en' (English, the text written in the code) or 'bn' (Bangla).
// t() reads the current language when it is called, so changing it needs a re-render (see App).
const LANGS = ['en', 'bn']
const STORAGE_KEY = 'sc_lang'

let current = (() => {
  try { const saved = localStorage.getItem(STORAGE_KEY); return LANGS.includes(saved) ? saved : 'en' } catch { return 'en' }
})()
document.documentElement.lang = current

export const getLang = () => current

export function setLang(lang) {
  if (!LANGS.includes(lang)) return
  current = lang
  document.documentElement.lang = lang
  try { localStorage.setItem(STORAGE_KEY, lang) } catch { /* the choice just is not remembered */ }
}

const locale = () => current === 'bn' ? 'bn-BD' : 'en-BD'

// Numbers in the current language's digits, e.g. 1,250 or ১,২৫০.
export const formatNumber = (value, options) => Number(value || 0).toLocaleString(locale(), options)

export const formatDate = (value, options = { day: 'numeric', month: 'short', year: 'numeric' }) =>
  value ? new Date(value).toLocaleDateString(locale(), options) : ''

export const formatTime = (value) => value ? new Date(value).toLocaleTimeString(locale(), { hour: '2-digit', minute: '2-digit' }) : ''

export const formatDateTime = (value) => value ? new Date(value).toLocaleString(locale()) : ''

// The English text for a Bangla entry, e.g. 'উত্তরা' → 'Uttara', so a place typed in Bangla can be searched
// in the database, which stores English names. Text with no entry comes back unchanged.
export const toEnglish = (text) => english[text?.trim()] ?? text

// The Bangla for an English name, whatever the interface language, e.g. 'Uttara' → 'উত্তরা' (voice search).
export const toBangla = (text) => bn[text] ?? text

// Translates English UI text. Text with no Bangla entry is shown in English.
// {name} placeholders are filled from vars; numbers are written in the current language's digits.
export function t(text, vars) {
  let out = current === 'bn' ? (bn[text] ?? text) : text
  if (vars) {
    out = out.replace(/\{(\w+)\}/g, (match, key) => {
      if (!(key in vars)) return match
      const value = vars[key]
      return typeof value === 'number' ? formatNumber(value) : String(value ?? '')
    })
  }
  return out
}
