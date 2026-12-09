import React from 'react'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { cleanup, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { PageErrorBoundary } from './views/components/PageErrorBoundary'

// The six-step form has its own tests; here a stand-in sends the finished application straight away.
vi.mock('./views/components/driver/DriverRegistrationForm', () => ({
  DriverRegistrationForm: ({ onSubmit, account }) => <button type="button" onClick={() => onSubmit({})}>{account ? 'Send profile' : 'Send application'}</button>,
}))

const reply = (status, body) => Promise.resolve(new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } }))
const token = `a.${btoa(JSON.stringify({ exp: Math.floor(Date.now() / 1000) + 3600 }))}.c`
const driver = { _id: 'u1', id: 'u1', name: 'Karim Uddin', email: 'karim@test.local', role: 'driver' }
const pending = { registered: true, applicationCode: 'DRV-1A2B3C4D', verificationStatus: 'PENDING', accountStatus: 'PENDING_VERIFICATION',
  submittedAt: '2026-11-10T08:00:00Z', requestedFields: [], assignments: [], nextStep: 'An administrator will review your documents.' }
const notFiled = { registered: false, requestedFields: [], assignments: [], nextStep: 'Your profile is not complete yet.' }
let status
let calls

beforeEach(() => {
  sessionStorage.clear(); localStorage.clear()
  Element.prototype.scrollIntoView = () => {}
  window.scrollTo = () => {}
  status = notFiled
  calls = []
  vi.stubGlobal('fetch', vi.fn((url, options = {}) => {
    const { pathname } = new URL(url)
    const method = options.method || 'GET'
    calls.push(`${method} ${pathname}`)
    if (method === 'POST' && pathname.endsWith('/auth/signup')) {
      const body = JSON.parse(options.body)
      return reply(200, { success: true, token, user: { ...driver, name: body.name, email: body.email, role: body.role } })
    }
    if (method === 'POST' && pathname === '/api/driver-registration/complete') { status = pending; return reply(201, { success: true, data: pending }) }
    if (pathname.endsWith('/auth/validate')) return reply(200, { success: true, valid: true, user: driver })
    if (pathname === '/api/driver-registration/status') return reply(200, { success: true, data: status })
    return reply(200, { success: true, data: [], count: 0 })
  }))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals(); vi.restoreAllMocks() })

it('signs a driver up with the basic form, then the profile is completed and waits for the admin', async () => {
  window.history.replaceState({}, '', '/register')
  const user = userEvent.setup()
  const { App } = await import('./views/App')
  render(<App />)
  await user.click(await screen.findByRole('checkbox', { name: /Register as Driver/ }, { timeout: 5000 }))
  expect(await screen.findByText('Create your driver account', {}, { timeout: 5000 })).toBeTruthy()
  await user.type(screen.getByPlaceholderText('e.g. Rahim Ahmed'), 'Karim Uddin')
  await user.type(screen.getByPlaceholderText('you@example.com'), 'karim@test.local')
  await user.type(screen.getByPlaceholderText('Create a password'), 'Drive2026')
  await user.type(screen.getByPlaceholderText('Type the same password again'), 'Drive2026')
  await user.click(screen.getByRole('button', { name: /Create account/ }))

  // Signed in as a driver with nothing on file: the rest of the profile comes next.
  await user.click(await screen.findByText('Send profile', {}, { timeout: 5000 }))
  expect(calls).toContain('POST /api/driver-registration/complete')
  expect(await screen.findByText('Please wait for admin verification', {}, { timeout: 3000 })).toBeTruthy()
  expect(window.location.pathname).toBe('/driver/status')
})

it('sends a driver who has not completed the profile from the status page to the form', async () => {
  // This tab's own sign-in (see session.js): the tab id in window.name matches the one in sessionStorage.
  window.name = 'sc-tab-test'
  sessionStorage.setItem('sc_tab_id', 'sc-tab-test')
  sessionStorage.setItem('sc_token', token)
  sessionStorage.setItem('sc_user', JSON.stringify(driver))
  window.history.replaceState({}, '', '/driver/status')
  const user = userEvent.setup()
  const { App } = await import('./views/App')
  render(<App />)
  await user.click(await screen.findByRole('button', { name: /Complete your profile/ }, { timeout: 5000 }))
  expect(await screen.findByText('Send profile', {}, { timeout: 5000 })).toBeTruthy()
})

it('asks a visitor to create the account first', async () => {
  window.history.replaceState({}, '', '/driver/register')
  const { App } = await import('./views/App')
  render(<App />)
  expect(await screen.findByText('First, create your driver account', {}, { timeout: 5000 })).toBeTruthy()
  expect(screen.queryByText('Send application')).toBeNull()
})

it('shows a message instead of a white screen when a page fails to draw', () => {
  vi.spyOn(console, 'error').mockImplementation(() => {})
  const Broken = () => { throw new Error('boom') }
  render(<PageErrorBoundary><Broken /></PageErrorBoundary>)
  expect(screen.getByText('This page could not be shown')).toBeTruthy()
  expect(screen.getByRole('button', { name: /Reload page/ })).toBeTruthy()
})
