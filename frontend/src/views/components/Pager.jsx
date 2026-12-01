import React from 'react'
import { ChevronLeft, ChevronRight } from 'lucide-react'
import { formatNumber, t } from '../../models/i18n'

// The page numbers to show: always the first and last page and the pages around the current one, with a gap ('…')
// where pages are skipped, so a long list never makes a long row of buttons. e.g. 1 … 4 5 6 … 12.
export function pageNumbers(page, pages) {
  if (pages <= 7) return Array.from({ length: pages }, (_, i) => i + 1)
  const around = [page - 1, page, page + 1].filter((n) => n > 1 && n < pages)
  const shown = [1, ...around, pages]
  const out = []
  shown.forEach((n, i) => {
    if (i && n - shown[i - 1] > 1) out.push(n - shown[i - 1] === 2 ? n - 1 : `gap-${n}`)
    out.push(n)
  })
  return out
}

// Previous · 1 2 3 · Next, under a list split into pages. Shows nothing for a list that fits on one page.
// label names the list for screen readers, e.g. "Travel preferences pages".
export function Pager({ page, pages, onPage, label }) {
  if (pages <= 1) return null
  return <nav className="pgr" aria-label={label || t('Pages')}>
    <button type="button" className="pgr-step" onClick={() => onPage(page - 1)} disabled={page <= 1}>
      <ChevronLeft size={16} aria-hidden="true" /> <span>{t('Previous')}</span>
    </button>
    <ol className="pgr-pages">
      {pageNumbers(page, pages).map((n) => typeof n === 'string'
        ? <li key={n} className="pgr-gap" aria-hidden="true">…</li>
        : <li key={n}><button type="button" className={`pgr-page${n === page ? ' is-current' : ''}`} onClick={() => onPage(n)}
          aria-current={n === page ? 'page' : undefined} aria-label={t('Page {n}', { n: formatNumber(n) })}>{formatNumber(n)}</button></li>)}
    </ol>
    <button type="button" className="pgr-step" onClick={() => onPage(page + 1)} disabled={page >= pages}>
      <span>{t('Next')}</span> <ChevronRight size={16} aria-hidden="true" />
    </button>
  </nav>
}
