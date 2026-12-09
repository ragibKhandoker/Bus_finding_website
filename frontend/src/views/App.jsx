import React, { Suspense, lazy, useCallback, useEffect, useRef, useState } from 'react'
import { Landmark, PhoneCall, MapPinned, Radio, Hourglass, ArrowRight, BadgeCheck, Bell, Building2, BusFront, ChevronDown, CircleHelp, ClipboardList, Heart, Lightbulb, House, Languages, LayoutDashboard, LayoutGrid, Map as MapIcon, MessageCircle, Menu, PackageSearch, Route, Search, ShieldCheck, Ticket, UserPlus, Users, X, Flame } from 'lucide-react'
import { useUnreadCount } from '../controllers/useUnreadCount'
import { ADMIN_FOCUS_EVENT, useAdminAlerts } from '../controllers/useAdminAlerts'
import { AdminAlert } from './components/AdminAlert'
import { NotificationBell } from './components/NotificationBell'
import { RESET_STORAGE_KEY } from '../models/passwordReset'
import { UNAUTHORIZED_EVENT, apiRequest as request, isTokenExpired, tokenExpiry } from '../models/api'
import { formatNumber, getLang, loadBangla, setLang, t } from '../models/i18n'
import { loadFullStyles } from './styles/fullStyles'
import { getTheme, setTheme, syncThemeColor } from '../models/theme'
import { continueLastSession, endSession, forgetLastSession, loadSession, saveSessionUser, startSession } from '../models/session'
import { ADMIN_FOCUS_KEY, NAVIGATE_EVENT, PAGE_LOADER_MS, PAGE_LOADER_NAMES, PAGE_PATHS, DRIVER_CONSOLE_PAGES, busOwnerApplicationPath, busPath, currentUrl, ownerBusPath, driverApplicationPath, driverTripPath, historyIndex, pageFromPath, paramFromPath, pushEntry, replaceEntry, ridePath } from '../controllers/router'
import { THEME_OPTIONS, ThemeMenu } from './components/common'
import { HomePage } from './pages/HomePage'
import { PageErrorBoundary } from './components/PageErrorBoundary'
import { Toaster, useToasts } from './components/Toaster'
import { UpdateBanner } from './components/UpdateBanner'
import { clearPersistentState } from '../controllers/usePersistentState'
import { captureReferralFromUrl } from '../models/promotions'
import { isStaleBuildError, reloadForNewVersion } from '../models/staleBuild'
import { useHeaderShadow, useRevealOnScroll } from '../controllers/useRevealOnScroll'
// Last, so its motion layers on top of every page's own stylesheet.
// The site-wide look (backdrop, glass surfaces, type, buttons) goes over everything else.
// The sign-in dialog's text, kept plain and high-contrast over the glass theme.
// Phones: steady backdrop and no rubber-band overscroll, so scrolling feels like an app.

// Every page except Home loads on demand, in its own file, so the first visit downloads only what Home needs.
// A page also waits for the full set of stylesheets (the first screen starts with only the ones it needs).
// If the page's file is gone because a new version went live while this tab was open, the tab reloads once (and keeps
// showing the loading state meanwhile) instead of showing "This page could not be shown".
const lazyPage = (load, name) => lazy(() => Promise.all([load(), loadFullStyles()]).then(([module]) => ({ default: module[name] }))
  .catch((error) => { if (isStaleBuildError(error) && reloadForNewVersion()) return new Promise(() => {}); throw error }))
const MapPage = lazyPage(() => import('./pages/MorePages'), 'MapPage')
const NotificationsPage = lazyPage(() => import('./pages/Notifications'), 'NotificationsPage')
const SupportPage = lazyPage(() => import('./pages/Support'), 'SupportPage')
const PrivacyPolicyPage = lazyPage(() => import('./pages/LegalPages'), 'PrivacyPolicyPage')
const TermsOfServicePage = lazyPage(() => import('./pages/LegalPages'), 'TermsOfServicePage')
// Dialogs that only some visitors ever open: downloaded when they are first needed, not with the first screen.
const AuthModal = lazy(() => import('./components/AuthModal').then((module) => ({ default: module.AuthModal })))
const ForcePasswordModal = lazy(() => import('./pages/Support').then((module) => ({ default: module.ForcePasswordModal })))
const VerificationPage = lazyPage(() => import('./pages/Verification'), 'VerificationPage')
const LostFoundPage = lazyPage(() => import('./pages/LostFound'), 'LostFoundPage')
const ComplaintPage = lazyPage(() => import('./pages/Complaints'), 'ComplaintPage')
const TravelPreferencePage = lazyPage(() => import('./pages/TravelPreferences'), 'TravelPreferencePage')
const RouteSuggestionPage = lazyPage(() => import('./pages/RouteSuggestions'), 'RouteSuggestionPage')
const BusCrowdReportPage = lazyPage(() => import('./pages/BusCrowdReports'), 'BusCrowdReportPage')
const MyCrowdReportsPage = lazyPage(() => import('./pages/BusCrowdReports'), 'MyCrowdReportsPage')
const FriendsPage = lazyPage(() => import('./pages/Friends'), 'FriendsPage')
const ChatPage = lazyPage(() => import('./pages/Chat'), 'ChatPage')
const RidePage = lazyPage(() => import('./pages/RideShare'), 'RidePage')
const RideDetailsPage = lazyPage(() => import('./pages/RideDetails'), 'RideDetailsPage')
const MyRidesPage = lazyPage(() => import('./pages/MyRides'), 'MyRidesPage')
const FavoritesPage = lazyPage(() => import('./pages/FavouriteDashboard'), 'FavouriteDashboard')
const BookBusPage = lazyPage(() => import('./pages/BookBus'), 'BookBusPage')
const AdminBookingsPage = lazyPage(() => import('./pages/AdminBookings'), 'AdminBookingsPage')
const DriverBookingsPage = lazyPage(() => import('./pages/driver/DriverBookingsPage'), 'DriverBookingsPage')
const DemandHeatmapPage = lazyPage(() => import('./pages/DemandHeatmap'), 'DemandHeatmapPage')
const DriverDemandPage = lazyPage(() => import('./pages/driver/DriverDemandPage'), 'DriverDemandPage')
const BoardingAssistantPage = lazyPage(() => import('./pages/BoardingAssistant'), 'BoardingAssistantPage')
const BusDetailPage = lazyPage(() => import('./pages/BusRoutesPage'), 'BusDetailPage')
const BusRoutesPage = lazyPage(() => import('./pages/BusRoutesPage'), 'BusRoutesPage')
const BusPage = lazyPage(() => import('./pages/BusPage'), 'BusPage')
const TripsPage = lazyPage(() => import('./pages/TripsPage'), 'TripsPage')
const ProfilePage = lazyPage(() => import('./pages/ProfilePage'), 'ProfilePage')
const AdminPage = lazyPage(() => import('./pages/AdminPage'), 'AdminPage')
const RegistrationTypeSelectionPage = lazyPage(() => import('./pages/RegistrationTypeSelectionPage'), 'RegistrationTypeSelectionPage')
const DriverRegistrationPage = lazyPage(() => import('./pages/DriverRegistrationPage'), 'DriverRegistrationPage')
const DriverVerificationStatusPage = lazyPage(() => import('./pages/DriverVerificationStatusPage'), 'DriverVerificationStatusPage')
const DriverDashboardPage = lazyPage(() => import('./pages/DriverDashboardPage'), 'DriverDashboardPage')
const DriverSchedulePage = lazyPage(() => import('./pages/driver/DriverSchedulePage'), 'DriverSchedulePage')
const DriverTripsPage = lazyPage(() => import('./pages/driver/DriverTripsPage'), 'DriverTripsPage')
const DriverTripDetailsPage = lazyPage(() => import('./pages/driver/DriverTripDetailsPage'), 'DriverTripDetailsPage')
const DriverTripHistoryPage = lazyPage(() => import('./pages/driver/DriverTripHistoryPage'), 'DriverTripHistoryPage')
const DriverUpcomingTripsPage = lazyPage(() => import('./pages/driver/DriverUpcomingTripsPage'), 'DriverUpcomingTripsPage')
const DriverAssignedBusPage = lazyPage(() => import('./pages/driver/DriverAssignedBusPage'), 'DriverAssignedBusPage')
const DriverAssignedRoutesPage = lazyPage(() => import('./pages/driver/DriverAssignedRoutesPage'), 'DriverAssignedRoutesPage')
const DriverWorkingStatusPage = lazyPage(() => import('./pages/driver/DriverWorkingStatusPage'), 'DriverWorkingStatusPage')
const DriverStatisticsPage = lazyPage(() => import('./pages/driver/DriverStatisticsPage'), 'DriverStatisticsPage')
const AdminDriverOperationsPage = lazyPage(() => import('./pages/AdminDriverOperationsPage'), 'AdminDriverOperationsPage')
const LiveBusTrackingPage = lazyPage(() => import('./pages/LiveBusTrackingPage'), 'LiveBusTrackingPage')
const AdminDriverVerificationPage = lazyPage(() => import('./pages/AdminDriverVerificationPage'), 'AdminDriverVerificationPage')
const AdminDriverApplicationDetailsPage = lazyPage(() => import('./pages/AdminDriverApplicationDetailsPage'), 'AdminDriverApplicationDetailsPage')
// Bus owner / transport owner registration, status and the admin's verification.
const BusOwnerRegistrationPage = lazyPage(() => import('./pages/BusOwnerRegistrationPage'), 'BusOwnerRegistrationPage')
const BusOwnerStatusPage = lazyPage(() => import('./pages/BusOwnerStatusPage'), 'BusOwnerStatusPage')
const AdminBusOwnerVerificationPage = lazyPage(() => import('./pages/AdminBusOwnerVerificationPage'), 'AdminBusOwnerVerificationPage')
const AdminBusOwnerApplicationPage = lazyPage(() => import('./pages/AdminBusOwnerVerificationPage'), 'AdminBusOwnerApplicationPage')
// A verified bus owner's own buses.
const OwnerBusesPage = lazyPage(() => import('./pages/OwnerBusesPage'), 'OwnerBusesPage')
const OwnerBusDetailsPage = lazyPage(() => import('./pages/OwnerBusesPage'), 'OwnerBusDetailsPage')
const OwnerBusFormPage = lazyPage(() => import('./pages/OwnerBusesPage'), 'OwnerBusFormPage')
const FleetTrackingPage = lazyPage(() => import('./pages/FleetTrackingPage'), 'FleetTrackingPage')
const FinancePage = lazyPage(() => import('./pages/FinancePage'), 'FinancePage')

export function PageLoader({ page }) {
  return (
    <div className="page-loader" role="status" aria-live="polite">
      <div className="page-loader-bar" aria-hidden="true" />
      <div className="page-loader-card">
        <div className="page-loader-scene" aria-hidden="true">
          <span className="page-loader-bus"><BusFront size={22} strokeWidth={2.4} /></span>
          <span className="page-loader-road" />
        </div>
        <b>{t('Opening {page}…', { page: t(PAGE_LOADER_NAMES[page] || page) })}</b>
        <span className="page-loader-dots" aria-hidden="true"><i /><i /><i /></span>
      </div>
    </div>
  )
}

// The name on the account button: the first name, or the first two words when the first is a title such as "Md.".
const shortName = (name) => {
  const words = String(name || '').trim().split(/\s+/).filter(Boolean)
  return words.length > 1 && /^(md|mohammad|mohammed|muhammad|mst|mrs?|ms|dr|engr)\.?$/i.test(words[0]) ? `${words[0]} ${words[1]}` : words[0] || ''
}

// The main links, each with its icon.
const NAV_ITEMS = [['Home', House], ['Find a bus', Search], ['Bus routes', Route], ['Ride share', Users], ['My trips', Ticket]]

// The phone bottom tab bar: three groups, each opening its main page and lit while any of its pages is open.
const APP_TABS = [
  { label: 'Commute', icon: BusFront, target: 'Find a bus', pages: ['Book a bus', 'Demand heatmap', 'Boarding assistant','Find a bus', 'Bus routes', 'Bus details', 'Live tracking', 'Crowd reports', 'My crowd reports', 'Ride share', 'Ride details', 'My rides', 'Map', 'Favourites', 'Travel preferences', 'My trips'] },
  { label: 'Help', icon: PhoneCall, target: 'Support', pages: ['Support', 'Complaints', 'Route suggestions', 'Lost & found', 'Verification'] },
  { label: 'Community', icon: Users, target: 'Friends', pages: ['Friends', 'Messages', 'Notifications'] },
]

// A verified bus owner's bus management.
const OWNER_BUS_PAGES = ['Owner buses', 'Owner bus new', 'Owner bus', 'Owner bus edit']

// The More menu, in sections. Driver, bus owner and admin sections appear only for those accounts.
const MORE_SECTIONS = (isDriver, isAdmin, isBusOwner = false) => [
  ['Commute', [['Book a bus', 'Book a bus pickup', BusFront], ['Boarding assistant', 'Boarding assistant', Hourglass], ['Demand heatmap', 'Bus demand heatmap', Flame], ['Live tracking', 'Live bus tracking', Radio], ['Crowd reports', 'Bus crowd & seats', Users], ['Map', 'Map & fare calculator', MapIcon], ['Favourites', 'Favourite buses', Heart], ['Travel preferences', 'Travel preferences', Route]]],
  ['People', [['Friends', 'Friends', UserPlus], ['Messages', 'Messages', MessageCircle], ['Notifications', 'Notifications', Bell]]],
  ['Help', [['Lost & found', 'Lost & found', PackageSearch], ['Complaints', 'Complaint & Feedback', ClipboardList], ['Route suggestions', 'Suggest a route or stop', Lightbulb], ['Verification', 'Account verification', BadgeCheck], ['Support', 'Contact admin', CircleHelp]]],
  ...(isDriver ? [['Driver', [['Driver dashboard', 'Driver dashboard', LayoutDashboard]]]] : []),
  ...(isBusOwner ? [['Bus owner', [['Fleet tracking', 'Live fleet tracking', MapPinned], ['Finance', 'Fuel & expenses', Landmark], ['Owner buses', 'My buses', BusFront], ['Bus owner status', 'My organisation & verification', Building2]]]] : []),
  ...(isAdmin ? [['Admin', [['Admin', 'Admin · Users', ShieldCheck], ['Driver verification', 'Admin · Driver verification', BadgeCheck], ['Bus owner verification', 'Admin · Bus owner verification', Building2], ['Driver operations', 'Admin · Driver schedules', BusFront], ['Admin bookings', 'Admin · Bus bookings & cash', Ticket]]]] : []),
]

export function App() {
  // This tab's own sign-in (see session.js). One that has already expired is dropped before the first render.
  const [initialSession] = useState(() => {
    const session = loadSession()
    if (session.token && isTokenExpired(session.token)) { endSession(); return { token: null, user: null } }
    return session
  })
  const [token, setToken] = useState(initialSession.token)
  const [user, setUser] = useState(initialSession.user)
  const [page, setPage] = useState(() => pageFromPath(window.location.pathname))
  // The item a detail page shows: the route on 'Bus details', the ride id on 'Ride details'.
  const [routeNumber, setRouteNumber] = useState(() => paramFromPath(window.location.pathname))
  const [mobileMenu, setMobileMenu] = useState(false)
  // Which footer group is unfolded on phones ('' = none).
  const [footerOpen, setFooterOpen] = useState('')
  const [moreMenu, setMoreMenu] = useState(false)
  // Close the More menu on a click/tap outside it or on Escape.
  const moreRef = useRef(null)
  useEffect(() => {
    if (!moreMenu) return
    const onPointer = (e) => { if (moreRef.current && !moreRef.current.contains(e.target)) setMoreMenu(false) }
    const onKey = (e) => { if (e.key === 'Escape') setMoreMenu(false) }
    document.addEventListener('pointerdown', onPointer)
    document.addEventListener('keydown', onKey)
    return () => { document.removeEventListener('pointerdown', onPointer); document.removeEventListener('keydown', onKey) }
  }, [moreMenu])
  const { toasts, notify, dismiss: dismissToast, remove: removeToast } = useToasts()
  const [authMode, setAuthMode] = useState('')
  // The account type chosen before the basic sign-up form: commuter, driver or bus_owner.
  const [signupRole, setSignupRole] = useState('commuter')
  // Sign-up happens on the Create account page, with this account type already picked.
  const openSignup = (role = 'commuter') => { setSignupRole(role); navigate('Register') }
  // After signing in or signing up, from the dialog or the Create account page. Changes only this tab; other tabs
  // keep their own account.
  const onAuthSuccess = (nextUser, nextToken, { admin = false, signup = false, password = '' } = {}) => {
    startSession(nextToken, nextUser)
    setToken(nextToken)
    setUser(nextUser)
    setTemporaryPassword(password)
    setAuthMode('')
    const role = nextUser.role?.toLowerCase()
    if (admin) navigate('Admin')
    // A new driver or bus owner made their account with the basic form; the rest of their application comes next.
    else if (signup && role === 'driver') navigate('Driver registration')
    else if (signup && role === 'bus_owner') navigate('Bus owner registration')
    // Drivers land on their dashboard, which shows the verification status until they are approved.
    else if (role === 'driver') navigate('Driver dashboard')
    // Bus owners land on their status page, which is also the bus owner area once they are approved.
    else if (role === 'bus_owner') navigate('Bus owner status')
    // A commuter who signed up or signed in on the Create account page goes on to the home page.
    else if (page === 'Register') navigate('Home')
    if (!nextUser.mustChangePassword) notify(nextUser.name ? t('Welcome, {name}!', { name: nextUser.name.split(' ')[0] }) : t('Welcome!'))
  }
  // The temporary password just used to sign in, kept in memory only so the new-password form can use it.
  const [temporaryPassword, setTemporaryPassword] = useState('')
  // Re-renders the whole app in the chosen language; t() reads the language set by setLang.
  const [lang, setLangState] = useState(getLang)
  // Switching to Bangla waits for the Bangla text (usually already downloaded in the background).
  const toggleLang = () => {
    const next = lang === 'bn' ? 'en' : 'bn'
    const apply = () => { setLang(next); setLangState(next) }
    if (next === 'bn') loadBangla().then(apply, () => notify(t('Could not load Bangla. Check your connection and try again.')))
    else apply()
  }
  const [theme, setThemeState] = useState(getTheme)
  const changeTheme = (next) => { setTheme(next); setThemeState(next) }
  useEffect(() => { syncThemeColor() }, [])

  // Shows a page and records it in the browser history as a new entry; replace swaps the current entry instead
  // (only for redirects). 'Bus details' also takes the route to show; search adds an address query ("?with=…").
  // Opening the page already shown (e.g. clicking the active tab again) adds no entry.
  const showPage = useCallback((target, { replace = false, route = null, search = '' } = {}) => {
    const path = target === 'Bus details' && route ? busPath(route) : target === 'Ride details' && route ? ridePath(route)
      : target === 'Driver application' && route ? driverApplicationPath(route) : target === 'Driver trip' && route ? driverTripPath(route)
      : target === 'Bus owner application' && route ? busOwnerApplicationPath(route)
      : (target === 'Owner bus' || target === 'Owner bus edit') && route ? ownerBusPath(route, target === 'Owner bus edit') : PAGE_PATHS[target] || '/'
    const same = search ? currentUrl() === path + search : window.location.pathname === path
    if (!same) {
      if (replace) replaceEntry(path + search, { page: target, scrollY: 0, busView: undefined })
      else pushEntry(path + search, { page: target })
    }
    setPage(target)
    setRouteNumber(route)
    setMobileMenu(false)
    setMoreMenu(false)
  }, [])
  // The first entry of this tab: note its place in the history (0 unless the tab was reloaded part-way through),
  // and show an unknown address as the home page with the matching URL in the address bar.
  useEffect(() => {
    const { pathname, search } = window.location
    const page = pageFromPath(pathname)
    const path = paramFromPath(pathname) ? pathname : PAGE_PATHS[page]
    replaceEntry(path === pathname ? window.location.href : path + (page === 'Home' ? '' : search), { idx: historyIndex() })
  }, [])
  // Back and forward: show whichever page the browser moved to.
  useEffect(() => {
    let timers = []
    const onPop = (event) => {
      setPage(pageFromPath(window.location.pathname))
      setRouteNumber(paramFromPath(window.location.pathname))
      setMobileMenu(false)
      setMoreMenu(false)
      setAuthMode('')
      window.scrollTo(0, 0)
      // Back to a page left part-way down: return to that spot. Pages fill in a moment later (lists load,
      // kept work is restored), so try again as the page grows.
      timers.forEach((id) => window.clearTimeout(id))
      const y = Number(event?.state?.scrollY)
      timers = y > 0 ? [60, 250, PAGE_LOADER_MS + 80, PAGE_LOADER_MS + 500].map((ms) => window.setTimeout(() => window.scrollTo(0, y), ms)) : []
    }
    window.addEventListener('popstate', onPop)
    return () => { timers.forEach((id) => window.clearTimeout(id)); window.removeEventListener('popstate', onPop) }
  }, [])
  // Signs this tab out; other tabs keep their own sign-in. revoke: also end the session on the server, which is
  // skipped when the server already rejected the token, and when this tab only borrowed another tab's session.
  const signOut = useCallback((message = t('You have been signed out.'), { revoke = true } = {}) => {
    // A driver sharing their location stops when they sign out (sent before the token is dropped).
    import('../models/liveLocation').then((module) => module.stopLiveShare()).catch(() => { /* nothing was being shared */ })
    const { token: current, owned } = endSession()
    // Work kept on pages (searches, drafts, forms) belongs to this account; the next person on this tab starts clean.
    clearPersistentState()
    // Google should not pick the last account on its own after signing out (its script is loaded with the sign-in form).
    try { window.google?.accounts?.id?.disableAutoSelect?.() } catch { /* not loaded */ }
    if (revoke && owned && current) {
      request('/auth/logout', { token: current, method: 'POST', ignoreUnauthorized: true }).catch(() => {})
    }
    // The server no longer accepts it, so do not offer it as "Continue as …" either.
    if (!revoke) forgetLastSession(current)
    setToken(null)
    setUser(null)
    showPage('Home')
    notify(message, 'info')
  }, [notify, showPage])
  // "Continue as …" in the sign-in form: use the most recent sign-in in this tab too.
  const continueAs = useCallback(() => {
    const last = continueLastSession()
    if (!last) return
    setToken(last.token)
    setUser(last.user)
    setAuthMode('')
    notify(t('Welcome, {name}!', { name: (last.user.name || '').split(' ')[0] }))
    // Pick up fresh details; a session that has ended comes back 401 and signs this tab out again.
    request('/auth/validate', { token: last.token }).then((data) => { if (data.user) { saveSessionUser(data.user); setUser(data.user) } }).catch(() => {})
  }, [notify])
  // Any request that comes back 401 with our token means the sign-in expired or the account is gone.
  useEffect(() => {
    const expired = () => signOut(t('Your session has expired. Please sign in again.'), { revoke: false })
    window.addEventListener(UNAUTHORIZED_EVENT, expired)
    return () => window.removeEventListener(UNAUTHORIZED_EVENT, expired)
  }, [signOut])
  // Sign out by itself the moment the token expires, even if no request is made.
  useEffect(() => {
    const expiry = token && tokenExpiry(token)
    if (!expiry) return
    // setTimeout overflows past ~24.8 days, so cap the wait; the effect re-arms when the token changes.
    const timer = window.setTimeout(() => signOut(t('Your session has expired. Please sign in again.'), { revoke: false }), Math.min(Math.max(expiry - Date.now(), 0), 2 ** 31 - 1))
    return () => window.clearTimeout(timer)
  }, [token, signOut])
  // Tabs do not follow each other's sign-in: each tab keeps the account it was signed in with, so one tab can
  // be the admin panel while another is a normal user. If another tab ends a session this tab shares, the
  // server rejects the token and the 401 handler above signs this tab out.
  // Check a saved sign-in once on load and refresh the stored profile from the server.
  useEffect(() => {
    if (!token) return
    request('/auth/validate', { token }).then((data) => {
      if (data.user) { saveSessionUser(data.user); setUser(data.user) }
    }).catch(() => {})
  }, []) // eslint-disable-line react-hooks/exhaustive-deps
  const signedIn = Boolean(token && user)
  // A friend's invite link (/offers?ref=CODE): the code is kept for the "Have a friend's code?" box on the Offers
  // page. Visitors are asked to create an account first; the box is filled in once they are signed in.
  useEffect(() => {
    if (captureReferralFromUrl() && !token) setAuthMode('signup')
  }, []) // eslint-disable-line react-hooks/exhaustive-deps
  const isAdmin = signedIn && user.role?.toLowerCase() === 'admin'
  const isDriver = signedIn && user.role?.toLowerCase() === 'driver'
  const isBusOwner = signedIn && user.role?.toLowerCase() === 'bus_owner'
  const unreadCount = useUnreadCount({ token, user, signedIn })
  const navigate = (target, options) => {
    showPage(target, options)
    window.scrollTo(0, 0)
  }
  // An address opened from inside the app (a notification's link): shown like any other page change.
  useEffect(() => {
    const onOpen = (event) => {
      const url = new URL(String(event.detail || '/'), window.location.origin)
      const route = paramFromPath(url.pathname)
      const target = pageFromPath(url.pathname)
      showPage(target, { route, search: target === 'Home' ? '' : url.search })
      window.scrollTo(0, 0)
    }
    window.addEventListener(NAVIGATE_EVENT, onOpen)
    return () => window.removeEventListener(NAVIGATE_EVENT, onOpen)
  }, [showPage])
  // Admins hear about new password requests, messages and verifications at once, on any page.
  const [adminAlert, dismissAdminAlert] = useAdminAlerts({ token, isAdmin })
  const openAdminAlert = () => {
    const focus = adminAlert?.focus
    dismissAdminAlert()
    if (page === 'Admin') { window.dispatchEvent(new CustomEvent(ADMIN_FOCUS_EVENT, { detail: focus })); return }
    try { sessionStorage.setItem(ADMIN_FOCUS_KEY, focus || '') } catch { /* opens on the default section */ }
    navigate('Admin')
  }
  // A short loading screen each time the page changes (tabs, links, back and forward), then the page fades in.
  const pageKey = page === 'Bus details' || page === 'Ride details' || page === 'Driver application' || page === 'Driver trip' || page === 'Bus owner application' || page === 'Owner bus' || page === 'Owner bus edit' ? `${page}:${routeNumber}` : page
  const [loadingPage, setLoadingPage] = useState('')
  const shownKey = useRef(pageKey)
  // True until the first move to another page: the page the site opens on is drawn without the fade-in.
  const firstView = useRef(true)
  // Scroll motion on every page: cards rise into view, and the header lifts once the page is scrolled.
  const mainRef = useRef(null)
  const headerRef = useRef(null)
  useRevealOnScroll(mainRef, pageKey)
  useHeaderShadow(headerRef)
  useEffect(() => {
    if (shownKey.current === pageKey) return
    firstView.current = false
    const from = shownKey.current.split(':')[0]
    shownKey.current = pageKey
    // Inside the driver console the pages share one layout and show cached data at once: no loading screen.
    if (DRIVER_CONSOLE_PAGES.includes(from) && DRIVER_CONSOLE_PAGES.includes(page)) return
    setLoadingPage(page)
    const timer = window.setTimeout(() => setLoadingPage(''), PAGE_LOADER_MS)
    return () => window.clearTimeout(timer)
  }, [pageKey]) // eslint-disable-line react-hooks/exhaustive-deps

  return (
    <div className="app-shell">
      <header className="topbar" ref={headerRef}>
        <button className="brand" onClick={() => navigate('Home')} aria-label={t('SmartCommute home')}>
          <span className="brand-icon"><BusFront size={19} strokeWidth={2.5} /></span>
          <span>smart<span className="brand-accent">commute</span><small>{t('DHAKA, MADE EASIER')}</small></span>
        </button>
        <button className="mobile-menu" onClick={() => setMobileMenu(!mobileMenu)} aria-label={t('Toggle navigation')}>
          {mobileMenu ? <X /> : <Menu />}
        </button>
        <nav className={mobileMenu ? 'nav-links open' : 'nav-links'}>
          {NAV_ITEMS.map(([item, Icon]) => {
            const current = page === item || (item === 'Bus routes' && page === 'Bus details') || (item === 'Ride share' && (page === 'Ride details' || page === 'My rides'))
            return <button key={item} className={current ? 'nav-link active' : 'nav-link'} aria-current={current ? 'page' : undefined} onClick={() => navigate(item)}>
              <Icon size={16} aria-hidden="true" className="nav-icon" /><span>{t(item)}</span></button>
          })}
          <div className="more-nav-wrap" ref={moreRef}>
            <button className={['Friends', 'Messages', 'Notifications', 'Lost & found', 'Complaints', 'Travel preferences', 'Route suggestions', 'Crowd reports', 'My crowd reports', 'Map', 'Favourites', 'Verification', 'Admin', 'Driver status', 'Driver verification', 'Driver application', 'Driver operations', 'Live tracking', 'Bus owner status', 'Bus owner verification', 'Fleet tracking', 'Finance', 'Bus owner application', ...OWNER_BUS_PAGES, ...DRIVER_CONSOLE_PAGES].includes(page) ? 'nav-link active' : 'nav-link'} aria-expanded={moreMenu} onClick={() => setMoreMenu(!moreMenu)}><LayoutGrid size={16} aria-hidden="true" className="nav-icon" /><span>{t('More')}</span> <ChevronDown size={13} className="nav-chevron" /></button>
            {moreMenu && <div className="more-nav-menu"><div className="more-nav-columns">{MORE_SECTIONS(isDriver, isAdmin, isBusOwner).map(([heading, items]) => <div key={heading} className="more-nav-section">
              <small className="more-nav-heading">{t(heading)}</small>
              {items.map(([target, label, Icon]) => {
                const current = page === target || (target === 'Crowd reports' && page === 'My crowd reports') || (target === 'Driver verification' && page === 'Driver application')
                  || (target === 'Bus owner verification' && page === 'Bus owner application')
                  || (target === 'Owner buses' && OWNER_BUS_PAGES.includes(page))
                  || (target === 'Driver dashboard' && (page === 'Driver status' || DRIVER_CONSOLE_PAGES.includes(page)))
                return <button key={target} className={current ? 'current' : ''} onClick={() => navigate(target)}>
                  <span className="more-nav-icon"><Icon size={15} aria-hidden="true" /></span><span className="more-nav-label">{t(label)}</span><ArrowRight size={13} /></button>
              })}
            </div>)}</div></div>}
          </div>
          {/* Phones only (shown by navbar.css): theme and language live here, so the bar has room for Sign up and Sign in. */}
          <div className="nav-display" role="group" aria-label={t('Display')}>
            <small className="more-nav-heading">{t('Display')}</small>
            <div className="nav-display-themes" role="radiogroup" aria-label={t('Theme')}>
              {THEME_OPTIONS.map(({ value, icon: Icon, label }) => <button key={value} type="button" role="radio" aria-checked={theme === value}
                className={theme === value ? 'selected' : ''} onClick={() => changeTheme(value)}><Icon size={15} aria-hidden="true" /> {t(label)}</button>)}
            </div>
            <button type="button" className="nav-display-lang" onClick={toggleLang}>
              <Languages size={15} aria-hidden="true" /> {lang === 'bn' ? 'Switch to English' : 'বাংলায় দেখুন'}</button>
          </div>
        </nav>
        <div className="top-actions">
          <ThemeMenu theme={theme} onChange={changeTheme} />
          <button className="lang-toggle" onClick={toggleLang} title={lang === 'bn' ? 'Switch to English' : 'বাংলায় দেখুন'} aria-label={lang === 'bn' ? 'Switch to English' : 'বাংলায় দেখুন'}>
            <Languages size={16} /><span className="lang-full">{lang === 'bn' ? 'English' : 'বাংলা'}</span><span className="lang-short">{lang === 'bn' ? 'EN' : 'বাং'}</span>
          </button>
          {signedIn ? (
            <>
              <NotificationBell count={unreadCount} onOpen={() => navigate('Notifications')} />
              <button className={`profile-chip${isAdmin ? ' is-admin' : ''}`} onClick={() => navigate('Profile')} title={isAdmin ? t('Admin profile') : undefined}>
                <span className="avatar">{isAdmin ? <ShieldCheck size={15} /> : user.name?.[0]?.toUpperCase() || 'U'}</span>
                <span className="profile-chip-text"><b>{isAdmin ? t('Admin') : shortName(user.name) || t('Account')}</b>
                  <small>{t(isAdmin ? 'Administrator' : isDriver ? 'Driver' : isBusOwner ? 'Bus owner' : 'Commuter')}</small></span><ChevronDown size={14} />
              </button>
            </>
          ) : <>
            <button className="button button-outline button-small top-signup" onClick={() => navigate('Register')}>{t('Sign up')}</button>
            <button className="button button-dark button-small" onClick={() => setAuthMode('login')}>{t('Sign in')} <ArrowRight size={15} /></button>
          </>}
        </div>
      </header>

      {loadingPage && <PageLoader page={loadingPage} />}
      {/* The first page after opening the site appears at once (is-first: no fade-in); later pages fade in. */}
      <main key={pageKey} ref={mainRef} className={loadingPage ? 'page-view is-loading' : firstView.current && shownKey.current === pageKey ? 'page-view is-first' : 'page-view'}>
        <PageErrorBoundary key={pageKey} onHome={() => navigate('Home')}>
        <Suspense fallback={<PageLoader page={page} />}>
        {page === 'Home' && <HomePage user={user} token={token} signedIn={signedIn} navigate={navigate} openAuth={() => setAuthMode('login')} />}
        {page === 'Find a bus' && <BusPage token={token} signedIn={signedIn} user={user} notify={notify} navigate={navigate} openAuth={() => setAuthMode('login')} />}
        {page === 'Bus routes' && <BusRoutesPage navigate={navigate} />}
        {page === 'Bus details' && <BusDetailPage key={routeNumber} routeNumber={routeNumber} token={token} user={user} signedIn={signedIn} notify={notify} navigate={navigate} openAuth={() => setAuthMode('login')} />}
        {page === 'Ride share' && <RidePage token={token} user={user} signedIn={signedIn} notify={notify} navigate={navigate} openAuth={() => setAuthMode('login')} />}
        {page === 'Ride details' && <RideDetailsPage key={routeNumber} rideId={routeNumber} token={token} user={user} signedIn={signedIn} notify={notify} navigate={navigate} openAuth={() => setAuthMode('login')} />}
        {page === 'My rides' && <MyRidesPage token={token} user={user} signedIn={signedIn} notify={notify} navigate={navigate} openAuth={() => setAuthMode('login')} />}
        {page === 'My trips' && <TripsPage token={token} signedIn={signedIn} notify={notify} navigate={navigate} openAuth={() => setAuthMode('login')} />}
        {page === 'Profile' && <ProfilePage user={user} token={token} signedIn={signedIn} navigate={navigate} updateUser={setUser} signOut={signOut} openAuth={() => setAuthMode('login')} notify={notify} />}
        {page === 'Friends' && <FriendsPage token={token} signedIn={signedIn} openAuth={() => setAuthMode('login')} onChat={(friend) => navigate('Messages', { search: `?with=${encodeURIComponent(friend.id || friend._id)}` })} notify={notify} />}
        {page === 'Messages' && <ChatPage token={token} user={user} signedIn={signedIn} openAuth={() => setAuthMode('login')} onFindFriends={() => navigate('Friends')} />}
        {page === 'Notifications' && <NotificationsPage token={token} user={user} signedIn={signedIn} openAuth={() => setAuthMode('login')} notify={notify} navigate={navigate} />}
        {page === 'Crowd reports' && <BusCrowdReportPage token={token} signedIn={signedIn} openAuth={() => setAuthMode('login')} notify={notify} navigate={navigate} />}
        {page === 'My crowd reports' && <MyCrowdReportsPage token={token} signedIn={signedIn} openAuth={() => setAuthMode('login')} notify={notify} navigate={navigate} />}
        {page === 'Complaints' && <ComplaintPage token={token} signedIn={signedIn} openAuth={() => setAuthMode('login')} notify={notify} />}
        {page === 'Route suggestions' && <RouteSuggestionPage token={token} signedIn={signedIn} openAuth={() => setAuthMode('login')} notify={notify} />}
        {page === 'Travel preferences' && <TravelPreferencePage token={token} signedIn={signedIn} openAuth={() => setAuthMode('login')} notify={notify} />}
        {page === 'Lost & found' && <LostFoundPage token={token} user={user} signedIn={signedIn} openAuth={() => setAuthMode('login')} notify={notify} />}
        {page === 'Favourites' && <FavoritesPage token={token} user={user} signedIn={signedIn} openAuth={() => setAuthMode('login')} notify={notify} navigate={navigate} />}
        {page === 'Map' && <MapPage token={token} user={user} signedIn={signedIn} openAuth={() => setAuthMode('login')} notify={notify} navigate={navigate} />}
        {page === 'Verification' && <VerificationPage token={token} user={user} signedIn={signedIn} openAuth={() => setAuthMode('login')} notify={notify} />}
        {page === 'Admin' && <AdminPage user={user} token={token} signedIn={signedIn} isAdmin={isAdmin} navigate={navigate} openAuth={() => setAuthMode('admin')} notify={notify} />}
        {page === 'Register' && <RegistrationTypeSelectionPage key={signupRole} initialRole={signupRole} signedIn={signedIn} user={user} navigate={navigate} onSignOutAndRegister={() => { signOut(); navigate('Register') }} openSignIn={() => setAuthMode('login')} onSuccess={onAuthSuccess} />}
        {page === 'Driver registration' && <DriverRegistrationPage signedIn={signedIn} user={user} token={token} navigate={navigate} notify={notify} openSignup={openSignup} openSignIn={() => setAuthMode('login')} onRegistered={(nextUser, nextToken) => {
          startSession(nextToken, nextUser)
          setToken(nextToken)
          setUser(nextUser)
        }} />}
        {page === 'Bus owner registration' && <BusOwnerRegistrationPage signedIn={signedIn} user={user} token={token} navigate={navigate} notify={notify} openSignup={openSignup} openSignIn={() => setAuthMode('login')} onRegistered={(nextUser, nextToken) => {
          startSession(nextToken, nextUser)
          setToken(nextToken)
          setUser(nextUser)
        }} />}
        {page === 'Bus owner status' && <BusOwnerStatusPage token={token} user={user} signedIn={signedIn} openAuth={() => setAuthMode('login')} navigate={navigate} />}
        {OWNER_BUS_PAGES.includes(page) && (() => {
          const ownerProps = { token, user, signedIn, openAuth: () => setAuthMode('login'), navigate, notify }
          if (page === 'Owner buses') return <OwnerBusesPage {...ownerProps} />
          if (page === 'Owner bus') return <OwnerBusDetailsPage key={pageKey} {...ownerProps} busId={routeNumber} />
          return <OwnerBusFormPage key={pageKey} {...ownerProps} busId={page === 'Owner bus edit' ? routeNumber : null} />
        })()}
        {page === 'Fleet tracking' && <FleetTrackingPage token={token} user={user} signedIn={signedIn} openAuth={() => setAuthMode('login')} navigate={navigate} notify={notify} />}
        {page === 'Finance' && <FinancePage token={token} user={user} signedIn={signedIn} openAuth={() => setAuthMode('login')} navigate={navigate} notify={notify} />}
        {page === 'Bus owner verification' && <AdminBusOwnerVerificationPage token={token} signedIn={signedIn} isAdmin={isAdmin} openAuth={() => setAuthMode('admin')} navigate={navigate} />}
        {page === 'Bus owner application' && <AdminBusOwnerApplicationPage key={routeNumber} userId={routeNumber} token={token} signedIn={signedIn} isAdmin={isAdmin} openAuth={() => setAuthMode('admin')} navigate={navigate} notify={notify} />}
        {page === 'Driver status' && <DriverVerificationStatusPage token={token} user={user} signedIn={signedIn} openAuth={() => setAuthMode('login')} navigate={navigate} notify={notify} />}
        {DRIVER_CONSOLE_PAGES.includes(page) && (() => {
          // F22: the driver console. Every page shares the sidebar layout and the verification gate.
          const driverProps = { token, user, signedIn, openAuth: () => setAuthMode('login'), navigate, notify, signOut: () => signOut() }
          const Page = { 'Driver dashboard': DriverDashboardPage, 'Driver bus': DriverAssignedBusPage, 'Driver schedule': DriverSchedulePage, 'Driver upcoming': DriverUpcomingTripsPage,
            'Driver trips': DriverTripsPage, 'Driver trip': DriverTripDetailsPage, 'Driver trip history': DriverTripHistoryPage, 'Driver routes': DriverAssignedRoutesPage,
            'Driver working status': DriverWorkingStatusPage, 'Driver statistics': DriverStatisticsPage, 'Driver bookings': DriverBookingsPage, 'Driver demand': DriverDemandPage }[page]
          return <Page key={pageKey} {...driverProps} tripId={routeNumber} />
        })()}
        {page === 'Live tracking' && <LiveBusTrackingPage token={token} signedIn={signedIn} openAuth={() => setAuthMode('login')} />}
        {page === 'Demand heatmap' && <DemandHeatmapPage token={token} signedIn={signedIn} openAuth={() => setAuthMode('login')} />}
        {page === 'Boarding assistant' && <BoardingAssistantPage token={token} signedIn={signedIn} openAuth={() => setAuthMode('login')} notify={notify} />}
        {page === 'Book a bus' && <BookBusPage token={token} user={user} signedIn={signedIn} openAuth={() => setAuthMode('login')} notify={notify} />}
        {page === 'Admin bookings' && <AdminBookingsPage token={token} signedIn={signedIn} isAdmin={isAdmin} openAuth={() => setAuthMode('admin')} navigate={navigate} />}
        {page === 'Driver operations' && <AdminDriverOperationsPage token={token} signedIn={signedIn} isAdmin={isAdmin} openAuth={() => setAuthMode('admin')} navigate={navigate} notify={notify} />}
        {page === 'Driver verification' && <AdminDriverVerificationPage token={token} signedIn={signedIn} isAdmin={isAdmin} openAuth={() => setAuthMode('admin')} navigate={navigate} />}
        {page === 'Driver application' && <AdminDriverApplicationDetailsPage key={routeNumber} driverId={routeNumber} token={token} signedIn={signedIn} isAdmin={isAdmin} openAuth={() => setAuthMode('admin')} navigate={navigate} notify={notify} />}
        {page === 'Privacy' && <PrivacyPolicyPage navigate={navigate} />}
        {page === 'Terms' && <TermsOfServicePage navigate={navigate} />}
        {page === 'Support' && <SupportPage token={token} user={user} signedIn={signedIn} openAuth={() => setAuthMode('login')} navigate={navigate} />}
        </Suspense>
        </PageErrorBoundary>
      </main>

      <footer className="site-footer">
        <div className="site-footer-inner">
          <div className="site-footer-about">
            <span className="footer-brand"><span className="brand-icon"><BusFront size={16} strokeWidth={2.5} /></span> {t('SmartCommute')}</span>
            <p>{t('Bus routes, live tracking and ride sharing for everyday commuters in Dhaka.')}</p>
            <button onClick={() => navigate('Support')}><CircleHelp size={14} /> {t('Contact admin')}</button>
          </div>
          {/* On phones each group folds open like an app's settings list; on wider screens all groups are shown. */}
          {[
            ['Commute', [['Book a bus', 'Book a bus pickup', BusFront], ['Boarding assistant', 'Boarding assistant', Hourglass], ['Demand heatmap', 'Bus demand heatmap', Flame], ['Find a bus', 'Find a bus', Search], ['Live tracking', 'Live bus tracking', Radio], ['Crowd reports', 'Bus crowd & seats', Users], ['Ride share', 'Ride share', Users], ['Map', 'Map & fare calculator', MapIcon], ['Favourites', 'Favourite buses', Heart], ['Travel preferences', 'Travel preferences', Route], ['My trips', 'My trips', Ticket]]],
            ['Help', [['Support', 'Contact admin', CircleHelp], ['Complaints', 'Complaint & Feedback', ClipboardList], ['Route suggestions', 'Suggest a route or stop', Lightbulb], ['Lost & found', 'Lost & found', PackageSearch], ['Verification', 'Account verification', BadgeCheck]]],
            ['Community', [['Friends', 'Friends', UserPlus], ['Messages', 'Messages', MessageCircle], ['Notifications', 'Notifications', Bell]]],
          ].map(([heading, links]) => {
            const open = footerOpen === heading
            return <nav key={heading} className={`site-footer-col${open ? ' open' : ''}`} aria-label={t(heading)}>
              <button type="button" className="site-footer-toggle" aria-expanded={open} aria-controls={`footer-${heading}`} onClick={() => setFooterOpen(open ? '' : heading)}>
                <b>{t(heading)}</b><small>{t('{n} links', { n: links.length })}</small><ChevronDown size={16} aria-hidden="true" /></button>
              <div className="site-footer-links" id={`footer-${heading}`}>
                {links.map(([target, label, Icon]) => <button key={target} onClick={() => navigate(target)}><Icon size={15} aria-hidden="true" className="site-footer-icon" /><span>{t(label)}</span></button>)}
              </div>
            </nav>
          })}
        </div>
        <div className="site-footer-bottom"><span>© {formatNumber(new Date().getFullYear(), { useGrouping: false })} {t('SmartCommute Dhaka')}</span><span className="site-footer-legal"><button type="button" onClick={() => navigate('Privacy')}>{t('Privacy Policy')}</button><button type="button" onClick={() => navigate('Terms')}>{t('Terms of Service')}</button></span><span>{t('Making every trip a little simpler.')}</span></div>
      </footer>
      {/* Phones only (app-feel.css): a fixed bottom tab bar, as in a mobile app. Each tab opens its group's main page and
          is highlighted while any page of that group is open. */}
      <nav className="app-tabbar" aria-label={t('Main sections')}>
        {APP_TABS.map(({ label, icon: Icon, target, pages }) => {
          const current = pages.includes(page)
          return <button key={label} type="button" className={current ? 'active' : ''} aria-current={current ? 'page' : undefined} onClick={() => navigate(target)}>
            <span className="app-tabbar-icon"><Icon size={21} aria-hidden="true" /></span><span>{t(label)}</span></button>
        })}
      </nav>
      <Toaster toasts={toasts} onDismiss={dismissToast} onRemove={removeToast} />
      <UpdateBanner />
      {isAdmin && <AdminAlert alert={adminAlert} onView={openAdminAlert} onClose={dismissAdminAlert} />}
      <Suspense fallback={null}>
      {authMode && <AuthModal mode={authMode} onMode={setAuthMode} signupRole={signupRole} onClose={() => setAuthMode('')} onContinue={continueAs}
        onRegister={() => { setAuthMode(''); navigate('Register') }} onSuccess={onAuthSuccess} />}
      {/* Signed in with a temporary password from an admin: a new password comes before anything else. */}
      {signedIn && user.mustChangePassword && <ForcePasswordModal token={token} user={user} initialPassword={temporaryPassword}
        onSignOut={() => { setTemporaryPassword(''); signOut() }}
        onDone={(nextUser) => {
          const updated = { ...user, ...nextUser, mustChangePassword: false }
          saveSessionUser(updated)
          setUser(updated)
          setTemporaryPassword('')
          try { localStorage.removeItem(RESET_STORAGE_KEY) } catch { /* nothing saved */ }
          notify(t('Your new password is saved. Welcome back!'))
        }} />}
      </Suspense>
    </div>
  )
}
