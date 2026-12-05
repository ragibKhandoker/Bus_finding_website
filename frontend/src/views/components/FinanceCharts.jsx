import React, { useState } from 'react'
import { formatNumber, t } from '../../models/i18n'
import { CATEGORY_SHORT, monthLabel, percentText, quantityText, taka, takaShort } from '../../models/finance'

// The financial charts, drawn with plain HTML so they follow the site's themes and need no chart library.
// Two series colours only (validated pair): blue = revenue / profit, orange = expenses / loss. Every chart has a hover /
// focus tooltip, a legend when it has two series, and the same numbers in a table for screen readers.

const niceTop = (max) => {
  if (max <= 0) return 1
  const p = 10 ** Math.floor(Math.log10(max))
  const steps = [1, 2, 2.5, 5, 10]
  return steps.map((s) => s * p).find((v) => v >= max) || 10 * p
}

function Legend({ items }) {
  return <ul className="fin-legend">{items.map(([tone, label]) => <li key={label}><i className={`fin-swatch is-${tone}`} aria-hidden="true" />{t(label)}</li>)}</ul>
}

function Empty({ text }) {
  return <p className="fin-chart-empty">{t(text)}</p>
}

// Revenue and expenses per month, side by side; the profit is in the tooltip and the table.
export function MonthlyChart({ months }) {
  const [hover, setHover] = useState(null)
  const top = niceTop(Math.max(0, ...months.flatMap((m) => [m.revenue, m.expenses])))
  if (!months.some((m) => m.revenue || m.expenses)) return <figure className="fin-chart"><figcaption>{t('Revenue vs expenses by month')}</figcaption><Empty text="No money recorded in these months yet." /></figure>
  return <figure className="fin-chart">
    <figcaption>{t('Revenue vs expenses by month')}</figcaption>
    <Legend items={[['rev', 'Revenue'], ['exp', 'Expenses']]} />
    <div className="fin-plot" aria-hidden="true">
      <div className="fin-grid">{[top, top / 2, 0].map((v) => <span key={v}><em>{takaShort(v)}</em></span>)}</div>
      <div className="fin-cols">
        {months.map((m, i) => <div key={m.month} className="fin-col" tabIndex={0} onMouseEnter={() => setHover(i)} onMouseLeave={() => setHover(null)}
          onFocus={() => setHover(i)} onBlur={() => setHover(null)}>
          <div className="fin-pair">
            <span className="fin-bar is-rev" style={{ height: `${(m.revenue / top) * 100}%` }} />
            <span className="fin-bar is-exp" style={{ height: `${(m.expenses / top) * 100}%` }} />
          </div>
          <small>{monthLabel(m.month)}</small>
          {hover === i && <span className="fin-tip" role="tooltip"><b>{monthLabel(m.month, true)}</b>
            <span><i className="fin-swatch is-rev" />{t('Revenue')} {taka(m.revenue)}</span>
            <span><i className="fin-swatch is-exp" />{t('Expenses')} {taka(m.expenses)}</span>
            <span className={m.profit < 0 ? 'is-loss' : ''}>{t(m.profit < 0 ? 'Loss' : 'Profit')} {taka(m.profit, { sign: true })}</span></span>}
        </div>)}
      </div>
    </div>
    <table className="sr-only"><caption>{t('Revenue vs expenses by month')}</caption>
      <thead><tr><th>{t('Month')}</th><th>{t('Revenue')}</th><th>{t('Expenses')}</th><th>{t('Net profit / loss')}</th></tr></thead>
      <tbody>{months.map((m) => <tr key={m.month}><th>{monthLabel(m.month, true)}</th><td>{taka(m.revenue)}</td><td>{taka(m.expenses)}</td><td>{taka(m.profit)}</td></tr>)}</tbody></table>
  </figure>
}

// Expenses by category: labelled horizontal bars, largest first (easier to compare than a pie).
export function CategoryChart({ categories }) {
  const rows = categories.filter((c) => c.amount > 0).sort((a, b) => b.amount - a.amount)
  const max = Math.max(1, ...rows.map((c) => c.amount))
  return <figure className="fin-chart">
    <figcaption>{t('Expense breakdown')}</figcaption>
    {rows.length === 0 ? <Empty text="No expenses in this period." /> : <ul className="fin-hbars">
      {rows.map((c) => <li key={c.category} tabIndex={0} title={`${t(CATEGORY_SHORT[c.category])}: ${taka(c.amount)} (${percentText(c.sharePercent)})`}>
        <span className="fin-hbar-label">{t(CATEGORY_SHORT[c.category])}</span>
        <span className="fin-hbar-track"><span className="fin-hbar is-exp" style={{ width: `${(c.amount / max) * 100}%` }} /></span>
        <span className="fin-hbar-value"><b>{taka(c.amount)}</b><small>{percentText(c.sharePercent)}</small></span>
      </li>)}
    </ul>}
  </figure>
}

// Profit (blue, to the right) or loss (orange, to the left) of each bus.
export function BusProfitChart({ buses }) {
  const rows = buses.filter((b) => b.revenue || b.expenses)
  const max = Math.max(1, ...rows.map((b) => Math.abs(b.profit)))
  return <figure className="fin-chart">
    <figcaption>{t('Profit or loss by bus')}</figcaption>
    {rows.length === 0 ? <Empty text="No money recorded for any bus in this period." /> : <>
      <Legend items={[['rev', 'Profit'], ['exp', 'Loss']]} />
      <ul className="fin-diverge">
        {rows.map((b) => <li key={b.busId} tabIndex={0} title={`${b.registrationNumber}: ${taka(b.profit, { sign: true })}`}>
          <span className="fin-hbar-label">{b.registrationNumber}</span>
          <span className="fin-diverge-track">
            <span className="fin-diverge-half is-left">{b.profit < 0 && <span className="fin-hbar is-exp" style={{ width: `${(Math.abs(b.profit) / max) * 100}%` }} />}</span>
            <span className="fin-diverge-half">{b.profit > 0 && <span className="fin-hbar is-rev" style={{ width: `${(b.profit / max) * 100}%` }} />}</span>
          </span>
          <span className={`fin-hbar-value${b.profit < 0 ? ' is-loss' : ''}`}><b>{taka(b.profit, { sign: true })}</b><small>{t(b.profit < 0 ? 'Loss' : 'Profit')}</small></span>
        </li>)}
      </ul>
    </>}
  </figure>
}

// Fuel cost per month (one series), with the quantity bought in the tooltip.
export function FuelChart({ months, title = 'Fuel cost by month' }) {
  const [hover, setHover] = useState(null)
  const top = niceTop(Math.max(0, ...months.map((m) => m.cost ?? m.fuelCost ?? 0)))
  const cost = (m) => m.cost ?? m.fuelCost ?? 0
  const litres = (m) => m.litres ?? m.fuelLitres ?? 0
  const cubic = (m) => m.cubicMetres ?? m.fuelCubicMetres ?? 0
  if (!months.some((m) => cost(m) > 0)) return <figure className="fin-chart"><figcaption>{t(title)}</figcaption><Empty text="No fuel recorded in these months yet." /></figure>
  return <figure className="fin-chart">
    <figcaption>{t(title)}</figcaption>
    <div className="fin-plot" aria-hidden="true">
      <div className="fin-grid">{[top, top / 2, 0].map((v) => <span key={v}><em>{takaShort(v)}</em></span>)}</div>
      <div className="fin-cols">
        {months.map((m, i) => <div key={m.month} className="fin-col" tabIndex={0} onMouseEnter={() => setHover(i)} onMouseLeave={() => setHover(null)}
          onFocus={() => setHover(i)} onBlur={() => setHover(null)}>
          <div className="fin-pair is-single"><span className="fin-bar is-exp" style={{ height: `${(cost(m) / top) * 100}%` }} /></div>
          <small>{monthLabel(m.month)}</small>
          {hover === i && <span className="fin-tip" role="tooltip"><b>{monthLabel(m.month, true)}</b>
            <span>{t('Fuel cost')} {taka(cost(m))}</span>
            {litres(m) > 0 && <span>{quantityText(litres(m), 'LITRE')}</span>}
            {cubic(m) > 0 && <span>{quantityText(cubic(m), 'CUBIC_METRE')}</span>}</span>}
        </div>)}
      </div>
    </div>
    <table className="sr-only"><caption>{t(title)}</caption>
      <tbody>{months.map((m) => <tr key={m.month}><th>{monthLabel(m.month, true)}</th><td>{taka(cost(m))}</td><td>{formatNumber(litres(m))} L</td></tr>)}</tbody></table>
  </figure>
}
