import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import {
  AlertTriangle, ArrowDownRight, ArrowUpRight, BarChart3, BusFront, ChevronLeft, ChevronRight, CircleAlert, Download, Eye, FileText, Fuel, Landmark,
  LayoutDashboard, Loader2, Lock, Pencil, Plus, Printer, Receipt, RefreshCw, Route, Trash2, TrendingUp, Trophy, Wallet, Wrench,
} from 'lucide-react'
import { formatNumber, t } from '../../models/i18n'
import {
  CATEGORY_SHORT, EXPENSE_CATEGORIES, addDays, FUEL_TYPES, PERIODS, REVENUE_SOURCES, TRIP_STATUS, categoryLabel, dateTimeText, dayText, dhakaToday,
  downloadCsv, financeApi, fuelTypeLabel, percentText, periodRange, quantityText, revenueSourceLabel, taka,
} from '../../models/finance'
import { SignInPrompt } from '../components/common'
import { ConfirmDialog, DvModal } from '../components/driver/DriverModals'
import { ExpenseForm, FuelForm, RevenueForm } from '../components/FinanceForms'
import { BusProfitChart, CategoryChart, FuelChart, MonthlyChart } from '../components/FinanceCharts'

// Fuel & expense management for bus owners: record fuel, running costs and cash revenue per bus and trip, and see
// revenue, expenses and profit per bus, trip, route and month. Only the owner's own company's records ever show.

const SECTIONS = [
  { key: 'overview', label: 'Financial overview', icon: LayoutDashboard, text: 'Revenue, expenses, profit and charts at a glance.' },
  { key: 'fuel', label: 'Fuel expenses', icon: Fuel, text: 'Record every fuel purchase with its receipt.' },
  { key: 'expenses', label: 'Trip expenses', icon: Wrench, text: 'Crew pay, tolls, repairs, parking and other costs.' },
  { key: 'revenue', label: 'Revenue & profit', icon: Wallet, text: 'Earnings and profit per bus, trip and route.' },
  { key: 'analytics', label: 'Expense analytics', icon: BarChart3, text: 'Best buses and routes, fuel use and unusual costs.' },
  { key: 'reports', label: 'Financial reports', icon: FileText, text: 'Daily, weekly and monthly reports as CSV or PDF.' },
]

export function FinancePage({ token, user, signedIn, openAuth, navigate, notify }) {
  if (!signedIn) return <div className="page inner-page dv-page"><SignInPrompt openAuth={openAuth} message={t('Sign in with your bus owner account to manage your expenses.')} /></div>
  if (user?.role !== 'bus_owner') {
    return <div className="page inner-page dv-page"><div className="dv-panel dv-empty"><span><BusFront size={24} /></span><b>{t('This page is for bus owners')}</b>
      <small>{t('Register as a bus owner to apply for a bus owner account.')}</small></div></div>
  }
  return <FinancePageShell><FinanceApp token={token} navigate={navigate} notify={notify} /></FinancePageShell>
}

// On phones each table row is shown as a card (see finance.css), which needs every cell to know its column's name.
// The cells get it from the table's header, also as tables load and change.
export function labelTableCells(root) {
  root.querySelectorAll('table.fin-table').forEach((table) => {
    // A header that is only there for screen readers (the action buttons' column) gives no visible label.
    const heads = [...table.querySelectorAll('thead th')].map((th) => (th.querySelector('.sr-only') ? '' : th.textContent.trim()))
    if (!heads.length) return
    table.classList.add('is-stackable')
    table.querySelectorAll('tbody tr').forEach((row) => [...row.children].forEach((cell, i) => {
      const label = cell.colSpan > 1 ? '' : heads[i] || ''
      if (cell.getAttribute('data-label') !== label) cell.setAttribute('data-label', label)
    }))
  })
}

function FinancePageShell({ children }) {
  const ref = useRef(null)
  useEffect(() => {
    const root = ref.current
    if (!root) return undefined
    labelTableCells(root)
    const watch = new MutationObserver(() => labelTableCells(root))
    watch.observe(root, { childList: true, subtree: true, characterData: true })
    return () => watch.disconnect()
  }, [])
  return <div ref={ref} className="page inner-page dv-page fin-page">{children}</div>
}

function FinanceApp({ token, navigate, notify }) {
  // No section is open on arrival: the owner picks one from the menu first.
  const [section, setSection] = useState(null)
  const [buses, setBuses] = useState({ status: 'loading', list: [], error: null })
  // No period is chosen on arrival: all records show until the owner picks one.
  const [period, setPeriod] = useState({ key: null, from: '', to: '', busId: '' })
  const [version, setVersion] = useState(0)
  const changed = useCallback(() => setVersion((v) => v + 1), [])
  const range = useMemo(() => periodRange(period.key, dhakaToday(), period), [period])

  const loadBuses = useCallback(async () => {
    setBuses((b) => ({ ...b, status: 'loading' }))
    try { setBuses({ status: 'ready', list: (await financeApi.buses(token)).data || [], error: null }) } catch (e) { setBuses({ status: 'error', list: [], error: e }) }
  }, [token])
  useEffect(() => { loadBuses() }, [loadBuses])
  const go = (key) => { setSection(key); window.scrollTo?.({ top: 0, behavior: 'smooth' }) }

  const head = <header className="fin-head">
    <span className="dv-big-icon"><Landmark size={26} /></span>
    <div><small>{t('Bus owner')}</small><h1>{t('Fuel & expenses')}</h1>
      <p>{t('Record fuel and running costs, see what each bus earns and spends, and find where money is leaking.')}</p></div>
  </header>

  if (buses.status === 'loading' && !buses.list.length) return <>{head}<div className="dv-panel dv-center" role="status"><Loader2 size={20} className="dv-spin" /> {t('Loading…')}</div></>
  if (buses.status === 'error') {
    if (buses.error?.status === 403) {
      return <>{head}<div className="dv-panel dv-empty"><span><Lock size={24} /></span><b>{t('Your organisation is not verified yet')}</b>
        <small>{t('Fuel & expense management opens once an administrator approves your organisation.')}</small>
        <button type="button" className="button button-green" onClick={() => navigate('Bus owner status')}>{t('See verification status')}</button></div></>
    }
    return <>{head}<div className="dv-alert danger" role="alert"><CircleAlert size={18} /><span>{t(buses.error?.message || 'Could not load your buses.')}</span>
      <button type="button" className="dv-chip" onClick={loadBuses}><RefreshCw size={13} /> {t('Try again')}</button></div></>
  }
  if (!buses.list.length) {
    return <>{head}<div className="dv-panel dv-empty"><span><BusFront size={24} /></span><b>{t('Add a bus first')}</b>
      <small>{t('Fuel, expenses and revenue are recorded per bus. Add your buses, then come back here.')}</small>
      <button type="button" className="button button-green" onClick={() => navigate('Owner bus new')}><Plus size={15} /> {t('Add a bus')}</button></div></>
  }

  const shared = { token, notify, buses: buses.list, range, period, setPeriod, version, changed, go }
  if (!section) {
    return <>
      {head}
      <nav className="fin-hub" aria-label={t('Fuel & expenses')}>
        {SECTIONS.map(({ key, label, text, icon: Icon }) => <button key={key} type="button" className="fin-hub-card" onClick={() => go(key)}>
          <span className="fin-hub-icon"><Icon size={20} aria-hidden="true" /></span>
          <span className="fin-hub-text"><b>{t(label)}</b><small>{t(text)}</small></span>
          <ChevronRight size={18} className="fin-hub-arrow" aria-hidden="true" />
        </button>)}
      </nav>
    </>
  }
  return <>
    {head}
    <div className="fin-layout">
      <nav className="fin-nav" aria-label={t('Fuel & expenses')}>
        {SECTIONS.map(({ key, label, icon: Icon }) => <button key={key} type="button" className={section === key ? 'is-active' : ''} aria-current={section === key ? 'page' : undefined}
          onClick={() => go(key)}><Icon size={17} aria-hidden="true" /> <span>{t(label)}</span></button>)}
      </nav>
      <div className="fin-main">
        <button type="button" className="fin-back" onClick={() => go(null)}><ChevronLeft size={16} aria-hidden="true" /> {t('All sections')}</button>
        {section === 'overview' && <Overview {...shared} />}
        {section === 'fuel' && <RecordSection kind="fuel" {...shared} />}
        {section === 'expenses' && <RecordSection kind="expenses" {...shared} />}
        {section === 'revenue' && <RevenueSection {...shared} />}
        {section === 'analytics' && <Analytics {...shared} />}
        {section === 'reports' && <Reports {...shared} />}
      </div>
    </div>
  </>
}

// ---- The period and bus filter (overview, revenue, analytics, reports) ----

function PeriodBar({ period, setPeriod, range, buses, extra }) {
  const set = (patch) => setPeriod((p) => ({ ...p, ...patch }))
  return <div className="fin-filters" role="group" aria-label={t('Period')}>
    <div className="fin-chips">{PERIODS.map((p) => <button key={p.key} type="button" className={`dv-chip${period.key === p.key ? ' is-active' : ''}`}
      aria-pressed={period.key === p.key} onClick={() => set(period.key === p.key ? { key: null } : p.key === 'custom' ? { key: 'custom', from: range.from, to: range.to } : { key: p.key })}>{t(p.label)}</button>)}</div>
    <div className="fin-filter-row">
      {period.key === 'custom' && <>
        <label className="fin-filter"><span>{t('From')}</span><input className="dv-input" type="date" value={period.from} max={period.to || dhakaToday()} onChange={(e) => set({ from: e.target.value })} /></label>
        <label className="fin-filter"><span>{t('To')}</span><input className="dv-input" type="date" value={period.to} min={period.from} max={dhakaToday()} onChange={(e) => set({ to: e.target.value })} /></label>
      </>}
      <label className="fin-filter"><span>{t('Bus')}</span>
        <select className="dv-input" value={period.busId} onChange={(e) => set({ busId: e.target.value })}>
          <option value="">{t('All buses')}</option>{buses.map((b) => <option key={b.id} value={b.id}>{b.registrationNumber}</option>)}
        </select></label>
      {extra}
    </div>
    <p className="fin-range">{period.key ? `${dayText(range.from)} – ${dayText(range.to)}` : t('All records · tap a period to narrow it down')}</p>
  </div>
}

function useSummary(range, busId, token, version) {
  const [state, setState] = useState({ status: 'loading', data: null, error: null })
  const load = useCallback(async () => {
    setState((s) => ({ ...s, status: 'loading' }))
    try { setState({ status: 'ready', data: (await financeApi.summary({ from: range.from, to: range.to, busId }, token)).data, error: null }) }
    catch (e) { setState({ status: 'error', data: null, error: e }) }
  }, [range.from, range.to, busId, token])
  useEffect(() => { load() }, [load, version])
  return [state, load]
}

function SummaryGate({ state, reload, children }) {
  if (state.status === 'error') return <div className="dv-alert danger" role="alert"><CircleAlert size={18} /><span>{t(state.error?.message || 'Could not load the figures.')}</span>
    <button type="button" className="dv-chip" onClick={reload}><RefreshCw size={13} /> {t('Try again')}</button></div>
  if (!state.data) return <div className="dv-panel dv-center" role="status"><Loader2 size={20} className="dv-spin" /> {t('Working out the figures…')}</div>
  return <div className={state.status === 'loading' ? 'fin-stale' : ''} aria-busy={state.status === 'loading'}>{children(state.data)}</div>
}

// ---- Overview ----

function StatCards({ totals }) {
  const cards = [
    { key: 'revenue', label: 'Total revenue', value: taka(totals.revenue), note: t('App {a} · Entered {m}', { a: taka(totals.appRevenue), m: taka(totals.manualRevenue) }), icon: ArrowUpRight, tone: 'rev' },
    { key: 'expenses', label: 'Total expenses', value: taka(totals.expenses), note: t('Fuel {f}', { f: taka(totals.fuelCost) }), icon: ArrowDownRight, tone: 'exp' },
    { key: 'profit', label: totals.profit < 0 ? 'Net loss' : 'Net profit', value: taka(totals.profit, { sign: true }), note: t('Margin {m}', { m: percentText(totals.marginPercent) }), icon: TrendingUp, tone: totals.profit < 0 ? 'loss' : 'profit' },
    { key: 'fuel', label: 'Total fuel cost', value: taka(totals.fuelCost), note: [totals.fuelLitres > 0 && quantityText(totals.fuelLitres, 'LITRE'), totals.fuelCubicMetres > 0 && quantityText(totals.fuelCubicMetres, 'CUBIC_METRE')].filter(Boolean).join(' · ') || t('No fuel recorded'), icon: Fuel, tone: 'fuel' },
    { key: 'trips', label: 'Completed trips', value: formatNumber(totals.trips), note: t('By your linked drivers'), icon: Route, tone: 'trips' },
  ]
  return <div className="fin-cards">{cards.map(({ key, label, value, note, icon: Icon, tone }) => <div key={key} className={`fin-card is-${tone}`}>
    <span className="fin-card-icon"><Icon size={18} aria-hidden="true" /></span>
    <small>{t(label)}</small><b>{value}</b><em>{note}</em>
  </div>)}</div>
}

function Overview({ token, buses, range, period, setPeriod, version, changed, notify, go }) {
  const [state, reload] = useSummary(range, period.busId, token, version)
  const [adding, setAdding] = useState(null)
  return <section aria-label={t('Financial overview')}>
    <div className="fin-section-head"><h2>{t('Financial overview')}</h2>
      <div className="dv-row">
        <button type="button" className="button button-outline" onClick={() => setAdding('fuel')}><Fuel size={15} /> {t('Add fuel')}</button>
        <button type="button" className="button button-outline" onClick={() => setAdding('expenses')}><Plus size={15} /> {t('Add expense')}</button>
        <button type="button" className="button button-outline" onClick={() => setAdding('revenue')}><Plus size={15} /> {t('Add revenue')}</button>
      </div></div>
    <PeriodBar period={period} setPeriod={setPeriod} range={range} buses={buses} />
    <SummaryGate state={state} reload={reload}>{(d) => <>
      <StatCards totals={d.totals} />
      {d.totals.revenue === 0 && d.totals.expenses === 0 && <div className="fin-empty-hint"><Receipt size={18} aria-hidden="true" />
        <span>{t('Nothing recorded in this period yet. Start with today’s fuel, crew pay and the cash the conductor handed over.')}</span></div>}
      <div className="fin-chart-grid">
        <div className="dv-panel"><MonthlyChart months={d.months} /></div>
        <div className="dv-panel"><CategoryChart categories={d.categories} /></div>
        <div className="dv-panel"><BusProfitChart buses={d.buses} /></div>
        <div className="dv-panel"><FuelChart months={d.months} /></div>
      </div>
      <Insights insights={d.insights} />
      {d.anomalies.length > 0 && <div className="dv-panel fin-alerts-preview"><h3><AlertTriangle size={17} /> {t('Worth a look')}</h3>
        <AnomalyList items={d.anomalies.slice(0, 3)} />
        {d.anomalies.length > 3 && <button type="button" className="dv-chip" onClick={() => go('analytics')}>{t('See all {n}', { n: d.anomalies.length })}</button>}</div>}
    </>}</SummaryGate>
    {adding === 'fuel' && <FuelForm buses={buses} token={token} notify={notify} defaultBusId={period.busId} onClose={() => setAdding(null)} onSaved={() => { setAdding(null); changed() }} />}
    {adding === 'expenses' && <ExpenseForm buses={buses} token={token} notify={notify} defaultBusId={period.busId} onClose={() => setAdding(null)} onSaved={() => { setAdding(null); changed() }} />}
    {adding === 'revenue' && <RevenueForm buses={buses} token={token} notify={notify} defaultBusId={period.busId} onClose={() => setAdding(null)} onSaved={() => { setAdding(null); changed() }} />}
  </section>
}

function Insights({ insights }) {
  const items = [
    { key: 'cost', icon: ArrowDownRight, label: 'Highest expense bus', item: insights.highestExpenseBus, note: 'Spent the most in this period', amount: (i) => taka(i.amount) },
    { key: 'bus', icon: Trophy, label: 'Most profitable bus', item: insights.mostProfitableBus, note: 'Highest net profit', amount: (i) => taka(i.amount, { sign: true }) },
    { key: 'route', icon: Route, label: 'Most profitable route', item: insights.mostProfitableRoute, note: 'From trips with linked revenue and costs', amount: (i) => taka(i.amount, { sign: true }) },
  ]
  return <div className="fin-insights">{items.map(({ key, icon: Icon, label, item, note, amount }) => <div key={key} className="fin-insight">
    <span className="fin-card-icon"><Icon size={17} aria-hidden="true" /></span>
    <div><small>{t(label)}</small>{item ? <><b>{item.name}</b><em>{amount(item)} · {t(note)}</em></> : <em>{t('Not enough data yet')}</em>}</div>
  </div>)}</div>
}

const ANOMALY_TEXT = {
  FUEL_SPIKE: 'Fuel purchase of {amount} is {ratio}× this bus’s usual {usual}.',
  EXPENSE_SPIKE: '{category} expense of {amount} is {ratio}× this bus’s usual {usual}.',
  PERIOD_SPIKE: 'Spent {amount} in this period, {ratio}× its usual {usual} for a period this long.',
}
function AnomalyList({ items }) {
  return <ul className="fin-anomalies">{items.map((a, i) => <li key={`${a.kind}-${a.recordId || a.busId}-${i}`}>
    <AlertTriangle size={16} aria-hidden="true" />
    <div><b>{a.registrationNumber}</b> <small>{dayText(a.date)}</small>
      <p>{t(ANOMALY_TEXT[a.kind], { amount: taka(a.amount), usual: taka(a.usual), ratio: formatNumber(a.ratio, { maximumFractionDigits: 1 }), category: t(CATEGORY_SHORT[a.category] || a.category) })}</p></div>
  </li>)}</ul>
}

// ---- Fuel and expense records ----

const RECORD = {
  fuel: {
    title: 'Fuel expenses', add: 'Add fuel', filterKey: 'fuelType', filterLabel: 'Fuel type', options: FUEL_TYPES.map((f) => [f.value, f.label]), empty: 'No fuel recorded yet',
    emptyText: 'Record every fuel purchase with its receipt, so you can see what each bus burns.',
  },
  expenses: {
    title: 'Trip expenses', add: 'Add expense', filterKey: 'category', filterLabel: 'Category', options: EXPENSE_CATEGORIES.map((c) => [c.value, c.label]), empty: 'No expenses recorded yet',
    emptyText: 'Record crew pay, tolls, repairs and other running costs, per trip when you can.',
  },
  revenue: {
    title: 'Revenue entered by hand', add: 'Add revenue', filterKey: 'source', filterLabel: 'Source', options: REVENUE_SOURCES.map((s) => [s.value, s.label]), empty: 'No revenue entered yet',
    emptyText: 'Enter cash fares and contract money here. Paid app bookings are counted automatically.',
  },
}

function useRecords(kind, filters, token, version) {
  const [state, setState] = useState({ status: 'loading', rows: [], total: 0, totalPages: 1, sum: 0, error: null })
  const load = useCallback(async () => {
    setState((s) => ({ ...s, status: 'loading' }))
    try {
      const d = await financeApi.list(kind, filters, token)
      setState({ status: 'ready', rows: d.data || [], total: d.total, totalPages: d.totalPages || 1, sum: d.sum, error: null })
    } catch (e) { setState((s) => ({ ...s, status: 'error', error: e })) }
  }, [kind, filters, token])
  useEffect(() => { load() }, [load, version])
  return [state, load]
}

function RecordSection({ kind, token, notify, buses, version, changed, embedded = false }) {
  const cfg = RECORD[kind]
  const [filters, setFilters] = useState({ busId: '', [cfg.filterKey]: '', from: '', to: '', sort: 'date_desc', page: 1, pageSize: 15 })
  const [records, reload] = useRecords(kind, filters, token, version)
  const [editing, setEditing] = useState(null) // { record } or { record: null } to add
  const [viewing, setViewing] = useState(null)
  const [deleting, setDeleting] = useState(null)
  const [busy, setBusy] = useState(false)
  const [receipt, setReceipt] = useState(null)
  const set = (patch) => setFilters((f) => ({ ...f, ...patch, page: patch.page ?? 1 }))
  const filtered = filters.busId || filters[cfg.filterKey] || filters.from || filters.to

  const remove = async () => {
    setBusy(true)
    try { const res = await financeApi.remove(kind, deleting.id, token); notify?.(t(res.message)); setDeleting(null); changed() }
    catch (e) { notify?.(t(e.message), 'error') }
    setBusy(false)
  }
  const showReceipt = async (receiptKind, record) => {
    setReceipt({ status: 'loading', url: null })
    try { setReceipt({ status: 'ready', url: URL.createObjectURL(await financeApi.receipt(receiptKind, record.id, token)) }) }
    catch (e) { setReceipt({ status: 'error', error: t(e.message) }) }
  }
  const closeReceipt = () => { if (receipt?.url) URL.revokeObjectURL(receipt.url); setReceipt(null) }
  const exportCsv = async () => {
    const to = filters.to || dhakaToday()
    // With no dates chosen: the last three years (the most one export may cover).
    try { await downloadCsv({ kind, from: filters.from || addDays(to, -(3 * 366 - 1)), to, busId: filters.busId }, token) }
    catch (e) { notify?.(t(e.message), 'error') }
  }

  return <section className={embedded ? 'dv-panel fin-records' : 'fin-records'} aria-label={t(cfg.title)}>
    <div className="fin-section-head">{embedded ? <h3>{t(cfg.title)}</h3> : <h2>{t(cfg.title)}</h2>}
      <div className="dv-row">
        <button type="button" className="button button-outline" onClick={exportCsv} disabled={!records.total}><Download size={15} /> {t('Export CSV')}</button>
        <button type="button" className="button button-green" onClick={() => setEditing({ record: null })}><Plus size={15} /> {t(cfg.add)}</button>
      </div></div>
    <div className="fin-filters">
      <div className="fin-filter-row">
        <label className="fin-filter"><span>{t('Bus')}</span><select className="dv-input" value={filters.busId} onChange={(e) => set({ busId: e.target.value })}>
          <option value="">{t('All buses')}</option>{buses.map((b) => <option key={b.id} value={b.id}>{b.registrationNumber}</option>)}</select></label>
        <label className="fin-filter"><span>{t(cfg.filterLabel)}</span><select className="dv-input" value={filters[cfg.filterKey]} onChange={(e) => set({ [cfg.filterKey]: e.target.value })}>
          <option value="">{t('All')}</option>{cfg.options.map(([v, l]) => <option key={v} value={v}>{t(l)}</option>)}</select></label>
        <label className="fin-filter"><span>{t('From')}</span><input className="dv-input" type="date" value={filters.from} max={filters.to || dhakaToday()} onChange={(e) => set({ from: e.target.value })} /></label>
        <label className="fin-filter"><span>{t('To')}</span><input className="dv-input" type="date" value={filters.to} min={filters.from} max={dhakaToday()} onChange={(e) => set({ to: e.target.value })} /></label>
        <label className="fin-filter"><span>{t('Sort')}</span><select className="dv-input" value={filters.sort} onChange={(e) => set({ sort: e.target.value })}>
          <option value="date_desc">{t('Newest first')}</option><option value="date_asc">{t('Oldest first')}</option>
          <option value="amount_desc">{t('Highest amount')}</option><option value="amount_asc">{t('Lowest amount')}</option></select></label>
        {filtered && <button type="button" className="dv-chip" onClick={() => setFilters((f) => ({ ...f, busId: '', [cfg.filterKey]: '', from: '', to: '', page: 1 }))}>{t('Clear filters')}</button>}
      </div>
    </div>

    {records.status === 'error' ? <div className="dv-alert danger" role="alert"><CircleAlert size={18} /><span>{t(records.error?.message || 'Could not load the records.')}</span>
      <button type="button" className="dv-chip" onClick={reload}><RefreshCw size={13} /> {t('Try again')}</button></div>
      : records.status === 'loading' && !records.rows.length ? <div className="dv-center" role="status"><Loader2 size={20} className="dv-spin" /> {t('Loading…')}</div>
        : !records.rows.length ? <div className="dv-empty fin-empty"><span><Receipt size={24} /></span><b>{t(filtered ? 'Nothing matches these filters' : cfg.empty)}</b>
          <small>{t(filtered ? 'Change or clear the filters.' : cfg.emptyText)}</small>
          {!filtered && <button type="button" className="button button-green" onClick={() => setEditing({ record: null })}><Plus size={15} /> {t(cfg.add)}</button>}</div>
          : <>
            <p className="fin-count" aria-live="polite">{t('{n} records · {sum} in total', { n: formatNumber(records.total), sum: taka(records.sum) })}</p>
            <div className="fin-table-wrap"><table className="fin-table">
              <thead><RecordHead kind={kind} /></thead>
              <tbody>{records.rows.map((r) => <tr key={r.id}><RecordCells kind={kind} r={r} />
                <td className="fin-actions">
                  <button type="button" className="dv-icon-button" title={t('View')} aria-label={t('View')} onClick={() => setViewing(r)}><Eye size={15} /></button>
                  <button type="button" className="dv-icon-button" title={t('Edit')} aria-label={t('Edit')} onClick={() => setEditing({ record: r })}><Pencil size={15} /></button>
                  <button type="button" className="dv-icon-button fin-delete" title={t('Delete')} aria-label={t('Delete')} onClick={() => setDeleting(r)}><Trash2 size={15} /></button>
                </td></tr>)}</tbody>
            </table></div>
            {records.totalPages > 1 && <nav className="dv-pager" aria-label={t('Pages')}>
              <button type="button" className="dv-chip" disabled={filters.page <= 1} onClick={() => set({ page: filters.page - 1 })}><ChevronLeft size={14} /> {t('Previous')}</button>
              <span>{t('Page {n} of {total}', { n: filters.page, total: records.totalPages })}</span>
              <button type="button" className="dv-chip" disabled={filters.page >= records.totalPages} onClick={() => set({ page: filters.page + 1 })}>{t('Next')} <ChevronRight size={14} /></button>
            </nav>}
          </>}

    {editing && kind === 'fuel' && <FuelForm record={editing.record} buses={buses} token={token} notify={notify} onViewReceipt={showReceipt} onClose={() => setEditing(null)} onSaved={() => { setEditing(null); changed() }} />}
    {editing && kind === 'expenses' && <ExpenseForm record={editing.record} buses={buses} token={token} notify={notify} onViewReceipt={showReceipt} onClose={() => setEditing(null)} onSaved={() => { setEditing(null); changed() }} />}
    {editing && kind === 'revenue' && <RevenueForm record={editing.record} buses={buses} token={token} notify={notify} onClose={() => setEditing(null)} onSaved={() => { setEditing(null); changed() }} />}
    {viewing && <RecordDetails kind={kind} r={viewing} onClose={() => setViewing(null)} onReceipt={() => showReceipt(kind, viewing)} onEdit={() => { setEditing({ record: viewing }); setViewing(null) }} />}
    {deleting && <ConfirmDialog title={t('Delete this record?')} tone="danger" busy={busy} confirmLabel={t('Yes, delete')}
      message={t('{amount} for {bus} on {date} will be removed from all totals. This cannot be undone.', { amount: taka(deleting.totalAmount ?? deleting.amount), bus: deleting.registrationNumber, date: dayText(deleting.date || deleting.spentOn || deleting.receivedOn) })}
      onConfirm={remove} onClose={() => setDeleting(null)} />}
    {receipt && <DvModal title={t('Receipt')} onClose={closeReceipt}>
      {receipt.status === 'loading' ? <div className="dv-center"><Loader2 size={20} className="dv-spin" /></div>
        : receipt.status === 'error' ? <p className="dv-alert danger"><CircleAlert size={16} /> {receipt.error}</p>
          : <img className="fin-receipt-image" src={receipt.url} alt={t('Receipt')} />}
    </DvModal>}
  </section>
}

function RecordHead({ kind }) {
  if (kind === 'fuel') return <tr><th>{t('Date')}</th><th>{t('Bus')}</th><th>{t('Fuel type')}</th><th className="num">{t('Quantity')}</th><th className="num">{t('Unit price')}</th><th className="num">{t('Total cost')}</th><th>{t('Fuel station')}</th><th><span className="sr-only">{t('Actions')}</span></th></tr>
  if (kind === 'expenses') return <tr><th>{t('Date')}</th><th>{t('Trip')}</th><th>{t('Bus')}</th><th>{t('Route')}</th><th>{t('Category')}</th><th className="num">{t('Amount')}</th><th>{t('Description')}</th><th><span className="sr-only">{t('Actions')}</span></th></tr>
  return <tr><th>{t('Date')}</th><th>{t('Bus')}</th><th>{t('Trip')}</th><th>{t('Source')}</th><th className="num">{t('Amount')}</th><th>{t('Description')}</th><th><span className="sr-only">{t('Actions')}</span></th></tr>
}

function RecordCells({ kind, r }) {
  if (kind === 'fuel') {
    return <><td>{dateTimeText(r.purchasedAt)}</td><td><b>{r.registrationNumber}</b>{r.tripCode && <small className="fin-sub">{r.tripCode}</small>}</td>
      <td>{t(fuelTypeLabel(r.fuelType))}</td><td className="num">{quantityText(r.quantity, r.unit)}</td><td className="num">{taka(r.unitPrice)}</td>
      <td className="num"><b>{taka(r.totalAmount)}</b>{r.hasReceipt && <Receipt size={13} className="fin-has-receipt" aria-label={t('Receipt attached')} />}</td><td>{r.stationName}</td></>
  }
  if (kind === 'expenses') {
    return <><td>{dayText(r.spentOn)}</td><td>{r.tripCode || <span className="fin-muted">{t('Daily')}</span>}</td><td><b>{r.registrationNumber}</b></td><td>{r.route || '—'}</td>
      <td>{t(categoryLabel(r.category))}</td><td className="num"><b>{taka(r.amount)}</b>{r.hasReceipt && <Receipt size={13} className="fin-has-receipt" aria-label={t('Receipt attached')} />}</td>
      <td className="fin-desc">{r.description || '—'}</td></>
  }
  return <><td>{dayText(r.receivedOn)}</td><td><b>{r.registrationNumber}</b></td><td>{r.tripCode || <span className="fin-muted">{t('Daily')}</span>}</td>
    <td>{t(revenueSourceLabel(r.source))}</td><td className="num"><b>{taka(r.amount)}</b></td><td className="fin-desc">{r.description || '—'}</td></>
}

function RecordDetails({ kind, r, onClose, onReceipt, onEdit }) {
  const rows = kind === 'fuel' ? [
    ['Bus', r.registrationNumber], ['Trip', r.tripCode || t('Not linked to a trip')], ['Fuel type', t(fuelTypeLabel(r.fuelType))], ['Quantity', quantityText(r.quantity, r.unit)],
    ['Price per unit', taka(r.unitPrice)], ['Total cost', taka(r.totalAmount)], ['Purchased', dateTimeText(r.purchasedAt)], ['Fuel station', r.stationName], ['Notes', r.notes || '—'],
  ] : kind === 'expenses' ? [
    ['Bus', r.registrationNumber], ['Trip', r.tripCode ? `${r.tripCode} · ${r.route}` : t('Not linked to a trip')], ['Category', t(categoryLabel(r.category))],
    ['Amount', taka(r.amount)], ['Date', dayText(r.spentOn)], ['Description', r.description || '—'],
  ] : [
    ['Bus', r.registrationNumber], ['Trip', r.tripCode ? `${r.tripCode} · ${r.route}` : t('Not linked to a trip')], ['Source', t(revenueSourceLabel(r.source))],
    ['Amount', taka(r.amount)], ['Date received', dayText(r.receivedOn)], ['Description', r.description || '—'],
  ]
  return <DvModal title={t(kind === 'fuel' ? 'Fuel expense' : kind === 'expenses' ? 'Expense' : 'Revenue')} subtitle={t('Recorded {time}', { time: dateTimeText(r.createdAt) })} onClose={onClose}>
    <dl className="dv-facts fin-facts">{rows.map(([k, v]) => <div key={k}><dt>{t(k)}</dt><dd>{v}</dd></div>)}</dl>
    <div className="dv-modal-actions">
      {r.hasReceipt && <button type="button" className="button button-outline" onClick={onReceipt}><Receipt size={15} /> {t('View receipt')}</button>}
      <button type="button" className="button button-green" onClick={onEdit}><Pencil size={15} /> {t('Edit')}</button>
    </div>
  </DvModal>
}

// ---- Revenue & profit ----

function RevenueSection(props) {
  const { token, buses, range, period, setPeriod, version } = props
  const [state, reload] = useSummary(range, period.busId, token, version)
  const [trip, setTrip] = useState(null)
  return <section aria-label={t('Revenue & profit')}>
    <div className="fin-section-head"><h2>{t('Revenue & profit')}</h2></div>
    <PeriodBar period={period} setPeriod={setPeriod} range={range} buses={buses} />
    <p className="fin-explain"><Wallet size={15} aria-hidden="true" /> {t('Revenue = paid, completed app bookings on your buses + money you entered below. Cancelled, expired and unpaid bookings are never counted. Net profit = revenue − all expenses.')}</p>
    <SummaryGate state={state} reload={reload}>{(d) => <>
      <StatCards totals={d.totals} />
      <BusTable buses={d.buses} />
      <TripTable trips={d.trips} onOpen={setTrip} />
      <RouteTable routes={d.routes} />
      {(d.unlinkedExpenses > 0 || d.unlinkedRevenue > 0) && <p className="fin-explain"><CircleAlert size={15} aria-hidden="true" /> {t('{e} of expenses and {r} of revenue in this period are not linked to a trip. They count for the bus and the totals, but not for trips or routes.', { e: taka(d.unlinkedExpenses), r: taka(d.unlinkedRevenue) })}</p>}
    </>}</SummaryGate>
    <RecordSection kind="revenue" embedded {...props} />
    {trip && <TripBreakdown tripId={trip} token={token} onClose={() => setTrip(null)} />}
  </section>
}

const profitCell = (v) => <td className={`num${v < 0 ? ' is-loss' : ' is-profit'}`}><b>{taka(v, { sign: true })}</b></td>

function BusTable({ buses }) {
  return <div className="dv-panel"><h3><BusFront size={17} /> {t('Bus-wise summary')}</h3>
    <div className="fin-table-wrap"><table className="fin-table">
      <thead><tr><th>{t('Bus')}</th><th className="num">{t('Trips')}</th><th className="num">{t('Revenue')}</th><th className="num">{t('Fuel')}</th><th className="num">{t('Driver & helper')}</th>
        <th className="num">{t('Maintenance')}</th><th className="num">{t('Other')}</th><th className="num">{t('Total expenses')}</th><th className="num">{t('Net profit / loss')}</th></tr></thead>
      <tbody>{buses.map((b) => <tr key={b.busId}><td><b>{b.registrationNumber}</b></td><td className="num">{formatNumber(b.trips)}</td><td className="num">{taka(b.revenue)}</td>
        <td className="num">{taka(b.fuel)}</td><td className="num">{taka(b.crew)}</td><td className="num">{taka(b.maintenance)}</td><td className="num">{taka(b.other)}</td>
        <td className="num">{taka(b.expenses)}</td>{profitCell(b.profit)}</tr>)}</tbody>
    </table></div></div>
}

function TripTable({ trips, onOpen }) {
  const [page, setPage] = useState(1)
  const per = 10
  const pages = Math.max(1, Math.ceil(trips.length / per))
  const rows = trips.slice((page - 1) * per, page * per)
  return <div className="dv-panel"><h3><Route size={17} /> {t('Trip-wise summary')}</h3>
    {!trips.length ? <p className="fin-muted">{t('No trips in this period. Trips appear once a driver linked to your bus drives them.')}</p> : <>
      <div className="fin-table-wrap"><table className="fin-table">
        <thead><tr><th>{t('Trip')}</th><th>{t('Bus')}</th><th>{t('Route')}</th><th>{t('Date')}</th><th className="num">{t('Revenue')}</th><th className="num">{t('Expenses')}</th><th className="num">{t('Net profit / loss')}</th><th><span className="sr-only">{t('Details')}</span></th></tr></thead>
        <tbody>{rows.map((r) => <tr key={r.tripId}><td><b>{r.code}</b>{r.status !== 'COMPLETED' && <small className="fin-sub">{t(TRIP_STATUS[r.status] || r.status)}</small>}</td>
          <td>{r.registrationNumber}</td><td>{r.route}</td><td>{dayText(r.date)}</td><td className="num">{taka(r.revenue)}</td><td className="num">{taka(r.expenses)}</td>{profitCell(r.profit)}
          <td><button type="button" className="dv-chip" onClick={() => onOpen(r.tripId)}><Eye size={13} /> {t('Breakdown')}</button></td></tr>)}</tbody>
      </table></div>
      {pages > 1 && <nav className="dv-pager" aria-label={t('Pages')}>
        <button type="button" className="dv-chip" disabled={page <= 1} onClick={() => setPage(page - 1)}><ChevronLeft size={14} /> {t('Previous')}</button>
        <span>{t('Page {n} of {total}', { n: page, total: pages })}</span>
        <button type="button" className="dv-chip" disabled={page >= pages} onClick={() => setPage(page + 1)}>{t('Next')} <ChevronRight size={14} /></button></nav>}
    </>}
  </div>
}

function RouteTable({ routes }) {
  if (!routes.length) return null
  return <div className="dv-panel"><h3><Route size={17} /> {t('Route-wise summary')}</h3>
    <div className="fin-table-wrap"><table className="fin-table">
      <thead><tr><th>{t('Route')}</th><th className="num">{t('Trips')}</th><th className="num">{t('Revenue')}</th><th className="num">{t('Expenses')}</th><th className="num">{t('Net profit / loss')}</th></tr></thead>
      <tbody>{routes.map((r) => <tr key={r.routeId}><td><b>{r.route}</b></td><td className="num">{formatNumber(r.trips)}</td><td className="num">{taka(r.revenue)}</td><td className="num">{taka(r.expenses)}</td>{profitCell(r.profit)}</tr>)}</tbody>
    </table></div></div>
}

function TripBreakdown({ tripId, token, onClose }) {
  const [state, setState] = useState({ status: 'loading', data: null, error: '' })
  useEffect(() => {
    let live = true
    financeApi.trip(tripId, token).then((d) => live && setState({ status: 'ready', data: d.data, error: '' })).catch((e) => live && setState({ status: 'error', data: null, error: t(e.message) }))
    return () => { live = false }
  }, [tripId, token])
  const d = state.data
  return <DvModal title={t('Trip breakdown')} subtitle={d ? `${d.trip.code} · ${d.registrationNumber} · ${d.trip.route}` : ''} onClose={onClose} wide>
    {state.status === 'loading' ? <div className="dv-center"><Loader2 size={20} className="dv-spin" /></div>
      : state.status === 'error' ? <p className="dv-alert danger"><CircleAlert size={16} /> {state.error}</p> : <>
        <div className="fin-cards is-small">
          <div className="fin-card is-rev"><small>{t('Revenue')}</small><b>{taka(d.totalRevenue)}</b></div>
          <div className="fin-card is-exp"><small>{t('Expenses')}</small><b>{taka(d.totalExpenses)}</b></div>
          <div className={`fin-card ${d.profit < 0 ? 'is-loss' : 'is-profit'}`}><small>{t(d.profit < 0 ? 'Net loss' : 'Net profit')}</small><b>{taka(d.profit, { sign: true })}</b><em>{t('Margin {m}', { m: percentText(d.marginPercent) })}</em></div>
        </div>
        <p className="fin-muted">{dayText(d.trip.date)} · {d.trip.startStop} → {d.trip.endStop} · {t(TRIP_STATUS[d.trip.status] || d.trip.status)}</p>
        <table className="fin-table fin-breakdown"><tbody>
          <tr className="fin-group"><th colSpan={2}>{t('Revenue')}</th></tr>
          <tr><td>{t('App bookings ({n})', { n: d.appRevenue.bookings })}</td><td className="num">{taka(d.appRevenue.amount)}</td></tr>
          {d.revenue.map((r) => <tr key={r.id}><td>{t(revenueSourceLabel(r.source))}{r.description && <small className="fin-sub">{r.description}</small>}</td><td className="num">{taka(r.amount)}</td></tr>)}
          <tr className="fin-group"><th colSpan={2}>{t('Expenses')}</th></tr>
          {d.fuel.map((f) => <tr key={f.id}><td>{t('Fuel')}: {quantityText(f.quantity, f.unit)} · {f.stationName}</td><td className="num">{taka(f.totalAmount)}</td></tr>)}
          {d.expenses.map((e) => <tr key={e.id}><td>{t(categoryLabel(e.category))}{e.description && <small className="fin-sub">{e.description}</small>}</td><td className="num">{taka(e.amount)}</td></tr>)}
          {!d.fuel.length && !d.expenses.length && <tr><td colSpan={2} className="fin-muted">{t('No expenses linked to this trip.')}</td></tr>}
        </tbody></table>
      </>}
  </DvModal>
}

// ---- Analytics ----

function Analytics({ token, buses, range, period, setPeriod, version }) {
  const [state, reload] = useSummary(range, period.busId, token, version)
  return <section aria-label={t('Expense analytics')}>
    <div className="fin-section-head"><h2>{t('Expense analytics')}</h2></div>
    <PeriodBar period={period} setPeriod={setPeriod} range={range} buses={buses} />
    <SummaryGate state={state} reload={reload}>{(d) => <>
      <Insights insights={d.insights} />
      <div className="dv-panel"><h3><AlertTriangle size={17} /> {t('Unusual expenses')}</h3>
        <p className="fin-muted">{t('Compared with each bus’s own history. These are only hints to check, not proof that anything is wrong.')}</p>
        {d.anomalies.length ? <AnomalyList items={d.anomalies} /> : <p className="fin-ok">{t('Nothing unusual in this period.')}</p>}</div>
      <div className="dv-panel"><h3><Fuel size={17} /> {t('Fuel comparison')}</h3>
        <div className="fin-table-wrap"><table className="fin-table">
          <thead><tr><th>{t('Bus')}</th><th className="num">{t('Purchases')}</th><th className="num">{t('Diesel / petrol')}</th><th className="num">{t('CNG')}</th><th className="num">{t('Fuel cost')}</th>
            <th className="num">{t('Trips')}</th><th className="num">{t('Average fuel cost per trip')}</th></tr></thead>
          <tbody>{d.fuel.map((f) => <tr key={f.busId}><td><b>{f.registrationNumber}</b></td><td className="num">{formatNumber(f.purchases)}</td>
            <td className="num">{f.litres ? quantityText(f.litres, 'LITRE') : '—'}</td><td className="num">{f.cubicMetres ? quantityText(f.cubicMetres, 'CUBIC_METRE') : '—'}</td>
            <td className="num"><b>{taka(f.cost)}</b></td><td className="num">{formatNumber(f.trips)}</td><td className="num">{f.costPerTrip == null ? '—' : taka(f.costPerTrip)}</td></tr>)}</tbody>
        </table></div>
        <p className="fin-muted">{t('Mileage (km per litre) is not shown: trips do not record the odometer, so it could not be worked out reliably.')}</p>
      </div>
      <div className="fin-chart-grid">
        <div className="dv-panel"><FuelChart months={d.months} title={period.busId ? 'Fuel cost by month (this bus)' : 'Fuel cost by month (all buses)'} /></div>
        <div className="dv-panel"><CategoryChart categories={d.categories} /></div>
      </div>
      <RouteTable routes={d.routes} />
    </>}</SummaryGate>
  </section>
}

// ---- Reports ----

const REPORTS = [
  { key: 'summary', label: 'Financial summary', period: true },
  { key: 'buses', label: 'Bus-wise report' },
  { key: 'trips', label: 'Trip-wise report' },
  { key: 'routes', label: 'Route-wise report' },
  { key: 'fuel', label: 'Fuel expense report' },
  { key: 'categories', label: 'Category-wise expense report' },
  { key: 'expenses', label: 'All trip expenses' },
  { key: 'months', label: 'Monthly report' },
]
const REPORT_PERIODS = [['today', 'Daily'], ['week', 'Weekly'], ['month', 'Monthly'], ['lastMonth', 'Last month'], ['custom', 'Custom range']]

function Reports({ token, buses, period, setPeriod, version, notify }) {
  const [kind, setKind] = useState('summary')
  const [which, setWhich] = useState(null)
  const range = useMemo(() => periodRange(which, dhakaToday(), period), [which, period])
  const [state, reload] = useSummary(range, period.busId, token, version)
  const [saving, setSaving] = useState(false)
  const bus = buses.find((b) => b.id === period.busId)
  const exportCsv = async () => {
    setSaving(true)
    try { await downloadCsv({ kind, from: range.from, to: range.to, busId: period.busId }, token) } catch (e) { notify?.(t(e.message), 'error') }
    setSaving(false)
  }
  return <section aria-label={t('Financial reports')}>
    <div className="fin-section-head"><h2>{t('Financial reports')}</h2>
      <div className="dv-row">
        <button type="button" className="button button-outline" onClick={() => window.print()} disabled={!state.data}><Printer size={15} /> {t('Print / save as PDF')}</button>
        <button type="button" className="button button-green" onClick={exportCsv} disabled={saving}>{saving ? <Loader2 size={15} className="dv-spin" /> : <Download size={15} />} {t('Download CSV')}</button>
      </div></div>
    <div className="fin-filters">
      <div className="fin-chips">{REPORT_PERIODS.map(([k, l]) => <button key={k} type="button" className={`dv-chip${which === k ? ' is-active' : ''}`} aria-pressed={which === k}
        onClick={() => { setWhich(which === k ? null : k); if (k === 'custom' && which !== k) setPeriod((p) => ({ ...p, from: p.from || range.from, to: p.to || range.to })) }}>{t(l)}</button>)}</div>
      <div className="fin-filter-row">
        <label className="fin-filter"><span>{t('Report')}</span><select className="dv-input" value={kind} onChange={(e) => setKind(e.target.value)}>
          {REPORTS.map((r) => <option key={r.key} value={r.key}>{t(r.label)}</option>)}</select></label>
        {which === 'custom' && <>
          <label className="fin-filter"><span>{t('From')}</span><input className="dv-input" type="date" value={period.from} max={period.to || dhakaToday()} onChange={(e) => setPeriod((p) => ({ ...p, from: e.target.value }))} /></label>
          <label className="fin-filter"><span>{t('To')}</span><input className="dv-input" type="date" value={period.to} min={period.from} max={dhakaToday()} onChange={(e) => setPeriod((p) => ({ ...p, to: e.target.value }))} /></label>
        </>}
        <label className="fin-filter"><span>{t('Bus')}</span><select className="dv-input" value={period.busId} onChange={(e) => setPeriod((p) => ({ ...p, busId: e.target.value }))}>
          <option value="">{t('All buses')}</option>{buses.map((b) => <option key={b.id} value={b.id}>{b.registrationNumber}</option>)}</select></label>
      </div>
    </div>
    <SummaryGate state={state} reload={reload}>{(d) => <article className="fin-report dv-panel">
      <header><h3>{t(REPORTS.find((r) => r.key === kind).label)}</h3>
        <p>{dayText(range.from)} – {dayText(range.to)} · {bus ? bus.registrationNumber : t('All buses')}</p></header>
      <dl className="fin-report-totals">
        <div><dt>{t('Total revenue')}</dt><dd>{taka(d.totals.revenue)}</dd></div>
        <div><dt>{t('Total expenses')}</dt><dd>{taka(d.totals.expenses)}</dd></div>
        <div><dt>{t('Net profit / loss')}</dt><dd className={d.totals.profit < 0 ? 'is-loss' : 'is-profit'}>{taka(d.totals.profit, { sign: true })}</dd></div>
        <div><dt>{t('Profit margin')}</dt><dd>{percentText(d.totals.marginPercent)}</dd></div>
        <div><dt>{t('Fuel cost')}</dt><dd>{taka(d.totals.fuelCost)}</dd></div>
        <div><dt>{t('Completed trips')}</dt><dd>{formatNumber(d.totals.trips)}</dd></div>
      </dl>
      {(kind === 'summary' || kind === 'categories') && <ReportTable head={['Expense category', 'Amount', 'Share']} rows={d.categories.map((c) => [t(CATEGORY_SHORT[c.category]), taka(c.amount), percentText(c.sharePercent)])} />}
      {(kind === 'summary' || kind === 'buses') && <ReportTable head={['Bus', 'Trips', 'Revenue', 'Expenses', 'Net profit / loss']} rows={d.buses.map((b) => [b.registrationNumber, formatNumber(b.trips), taka(b.revenue), taka(b.expenses), taka(b.profit, { sign: true })])} />}
      {kind === 'trips' && <ReportTable head={['Trip', 'Bus', 'Route', 'Date', 'Revenue', 'Expenses', 'Net profit / loss']} rows={d.trips.map((r) => [r.code, r.registrationNumber, r.route, dayText(r.date), taka(r.revenue), taka(r.expenses), taka(r.profit, { sign: true })])} />}
      {kind === 'routes' && <ReportTable head={['Route', 'Trips', 'Revenue', 'Expenses', 'Net profit / loss']} rows={d.routes.map((r) => [r.route, formatNumber(r.trips), taka(r.revenue), taka(r.expenses), taka(r.profit, { sign: true })])} />}
      {kind === 'fuel' && <ReportTable head={['Bus', 'Purchases', 'Quantity', 'Fuel cost', 'Average fuel cost per trip']} rows={d.fuel.map((f) => [f.registrationNumber, formatNumber(f.purchases), [f.litres && quantityText(f.litres, 'LITRE'), f.cubicMetres && quantityText(f.cubicMetres, 'CUBIC_METRE')].filter(Boolean).join(' · ') || '—', taka(f.cost), f.costPerTrip == null ? '—' : taka(f.costPerTrip)])} />}
      {kind === 'months' && <ReportTable head={['Month', 'Revenue', 'Expenses', 'Net profit / loss', 'Fuel cost']} rows={d.months.map((m) => [m.month, taka(m.revenue), taka(m.expenses), taka(m.profit, { sign: true }), taka(m.fuelCost)])} />}
      {kind === 'expenses' && <p className="fin-muted">{t('Download the CSV for every expense record of this period, one per line.')}</p>}
      <p className="fin-report-foot">{t('Generated {time} from your recorded data in SmartCommute.', { time: dateTimeText(new Date().toISOString()) })}</p>
    </article>}</SummaryGate>
  </section>
}

function ReportTable({ head, rows }) {
  return <div className="fin-table-wrap"><table className="fin-table">
    <thead><tr>{head.map((h, i) => <th key={h} className={i ? 'num' : ''}>{t(h)}</th>)}</tr></thead>
    <tbody>{rows.length ? rows.map((r, i) => <tr key={i}>{r.map((c, j) => <td key={j} className={j ? 'num' : ''}>{c}</td>)}</tr>)
      : <tr><td colSpan={head.length} className="fin-muted">{t('No records in this period.')}</td></tr>}</tbody>
  </table></div>
}
