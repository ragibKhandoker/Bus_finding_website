import React from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { cleanup, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { RegistrationTypeSelectionPage } from './RegistrationTypeSelectionPage'
import { BusOwnerRegistrationPage } from './BusOwnerRegistrationPage'
import { BusOwnerStatusPage } from './BusOwnerStatusPage'
import { AdminBusOwnerApplicationPage, AdminBusOwnerVerificationPage } from './AdminBusOwnerVerificationPage'
import { emptyOwnerApplication, ownerStepProblems, requiredDocuments, toOwnerRegistrationBody } from '../../models/busOwner'

let routes, calls
const reply = (status, body) => Promise.resolve(new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } }))

beforeEach(() => {
  calls = []; routes = {}
  localStorage.clear()
  Element.prototype.scrollIntoView = () => {}
  URL.createObjectURL = () => 'blob:doc'
  URL.revokeObjectURL = () => {}
  vi.stubGlobal('fetch', vi.fn((url, options = {}) => {
    const { pathname, search } = new URL(url)
    const method = options.method || 'GET'
    const body = options.body && JSON.parse(options.body)
    calls.push({ method, path: pathname, search, body })
    const handler = routes[`${method} ${pathname}`]
    return handler ? handler({ body, search }) : reply(404, { success: false, message: 'Not found.' })
  }))
})
afterEach(() => { cleanup(); vi.unstubAllGlobals(); vi.restoreAllMocks() })

const complete = () => ({
  ...emptyOwnerApplication(),
  organizationName: 'Dhaka Metro Transport', organizationType: 'Transport Company', registrationNumber: '', tradeLicenseNumber: 'TRAD/DNCC/1234/2024',
  officeAddress: 'House 5, Motijheel', organizationPhone: '01712345678', organizationEmail: 'office@metro.test',
  representativeName: 'Rahim Ahmed', representativePhone: '01812345678', representativeEmail: 'rahim@metro.test', representativeDesignation: 'Owner', nidNumber: '1990123456789',
  email: 'owner@metro.test', password: 'Owner2026', confirmPassword: 'Owner2026', confirmAccuracy: true, acceptTerms: true,
})

describe('bus owner form rules', () => {
  it('needs a trade licence number from a company but not from an individual owner', () => {
    expect(ownerStepProblems('organization', { ...complete(), tradeLicenseNumber: '' }).tradeLicenseNumber).toMatch(/trade licence number/)
    expect(ownerStepProblems('organization', { ...complete(), organizationType: 'Individual Bus Owner', tradeLicenseNumber: '' })).toEqual({})
    expect(ownerStepProblems('organization', { ...complete(), organizationType: '' }).organizationType).toBeTruthy()
    expect(ownerStepProblems('organization', { ...complete(), organizationEmail: 'nope', organizationPhone: '123' })).toHaveProperty('organizationPhone')
  })

  it('checks the representative and the account', () => {
    const p = ownerStepProblems('representative', { ...complete(), nidNumber: '12345', representativeEmail: 'x@' })
    expect(p.nidNumber).toMatch(/10, 13 or 17/)
    expect(p.representativeEmail).toBeTruthy()
    const a = ownerStepProblems('account', { ...complete(), password: 'short', confirmPassword: 'other', acceptTerms: false })
    expect(a.password).toBeTruthy()
    expect(a.confirmPassword).toBeTruthy()
    expect(a.consent).toBeTruthy()
  })

  it('asks only for the documents that match the numbers given', () => {
    expect(requiredDocuments(complete())).toEqual(['representative_id', 'trade_license'])
    expect(requiredDocuments({ ...complete(), tradeLicenseNumber: '', registrationNumber: 'C-1' })).toEqual(['representative_id', 'registration_certificate'])
    expect(ownerStepProblems('documents', complete())).toHaveProperty('trade_license')
  })

  it('sends no role or status, and drops documents that are no longer needed', () => {
    const body = toOwnerRegistrationBody({ ...complete(), documents: {
      representative_id: { data: 'data:id' }, trade_license: { data: 'data:tl' }, registration_certificate: { data: 'data:rc' }, organization_logo: { data: 'data:logo' },
    } })
    expect(body.documents).toEqual({ representative_id: 'data:id', trade_license: 'data:tl', organization_logo: 'data:logo' })
    expect(body.registrationNumber).toBeNull()
    expect(body).not.toHaveProperty('role')
    expect(body).not.toHaveProperty('verificationStatus')
  })
})

describe('account type selection', () => {
  it('shows bus owner beside commuter and driver, with the basic sign-up form on the same page', async () => {
    const user = userEvent.setup()
    render(<RegistrationTypeSelectionPage openSignIn={() => {}} onSuccess={() => {}} signedIn={false} />)
    expect(screen.getByRole('checkbox', { name: /Register as Commuter/ })).toBeTruthy()
    expect(screen.getByRole('checkbox', { name: /Register as Driver/ })).toBeTruthy()
    await user.click(screen.getByRole('checkbox', { name: /Register as Bus Owner/ }))
    expect(screen.getByRole('heading', { name: 'Create your bus owner account' })).toBeTruthy()
  })
})

describe('bus owner registration page', () => {
  it('walks through the four steps and registers', async () => {
    const user = userEvent.setup()
    const navigate = vi.fn(), onRegistered = vi.fn(), notify = vi.fn()
    routes['POST /api/bus-owner-registration/register'] = ({ body }) => reply(201, {
      success: true, token: 'tok', user: { _id: 'u1', role: 'bus_owner', name: body.representativeName, email: body.email },
      data: { applicationCode: 'BOW-1A2B3C4D', verificationStatus: 'PENDING' },
    })
    render(<BusOwnerRegistrationPage signedIn={false} user={null} navigate={navigate} onRegistered={onRegistered} notify={notify} />)

    // Step 1: organisation. Continue is refused until it is complete.
    await user.click(screen.getByRole('button', { name: /^Continue$/ }))
    expect(screen.getByText('Enter the organisation name.')).toBeTruthy()
    await user.type(screen.getByLabelText(/^Organisation name/), 'Dhaka Metro Transport')
    await user.click(screen.getByRole('radio', { name: /Transport Company/ }))
    await user.type(screen.getByLabelText(/^Trade licence number/), 'TRAD/DNCC/1234/2024')
    await user.type(screen.getByLabelText(/^Office address/), 'House 5, Motijheel')
    await user.type(screen.getByLabelText(/^Organisation phone number/), '01712-345678')
    await user.type(screen.getByLabelText(/^Organisation email/), 'office@metro.test')
    await user.click(screen.getByRole('button', { name: /^Continue$/ }))

    // Step 2: representative.
    await user.type(await screen.findByLabelText(/^Full name/), 'Rahim Ahmed')
    await user.type(screen.getByLabelText(/^Phone number/), '01812345678')
    await user.type(screen.getByLabelText(/^Email address/), 'rahim@metro.test')
    await user.type(screen.getByLabelText(/^Designation/), 'Owner')
    await user.type(screen.getByLabelText(/^NID number/), '1990123456789')
    await user.click(screen.getByRole('button', { name: /^Continue$/ }))

    // Step 3: documents. The registration certificate is not asked for (no registration number was given).
    await screen.findByText(/Not needed because you left the number empty/)
    await user.click(screen.getByRole('button', { name: /^Continue$/ }))
    expect(screen.getByText(/Upload the trade licence document/)).toBeTruthy()
    const png = () => new File([new Uint8Array([137, 80, 78, 71])], 'doc.png', { type: 'image/png' })
    await user.upload(screen.getByLabelText(/^Trade licence document/), png())
    await user.upload(screen.getByLabelText(/^Representative identification document/), png())
    await screen.findAllByText('Ready to upload')
    await waitFor(() => expect(screen.getAllByText('Ready to upload')).toHaveLength(2))
    await user.click(screen.getByRole('button', { name: /^Continue$/ }))

    // Step 4: account and declarations, then submit.
    await user.type(await screen.findByLabelText(/^Sign-in email/), 'owner@metro.test')
    await user.type(screen.getByLabelText(/^Password\s*$/), 'Owner2026')
    await user.type(screen.getByLabelText(/^Confirm password/), 'Owner2026')
    await user.click(screen.getByRole('button', { name: /Submit application/ }))
    expect(screen.getByText('Tick both declarations to submit.')).toBeTruthy()
    for (const box of screen.getAllByRole('checkbox')) await user.click(box)
    await user.click(screen.getByRole('button', { name: /Submit application/ }))

    await waitFor(() => expect(navigate).toHaveBeenCalledWith('Bus owner status'))
    const sent = calls.find((c) => c.path === '/api/bus-owner-registration/register').body
    expect(sent).toMatchObject({ organizationName: 'Dhaka Metro Transport', organizationType: 'Transport Company', tradeLicenseNumber: 'TRAD/DNCC/1234/2024',
      registrationNumber: null, representativeDesignation: 'Owner', email: 'owner@metro.test' })
    expect(Object.keys(sent.documents).sort()).toEqual(['representative_id', 'trade_license'])
    expect(onRegistered).toHaveBeenCalledWith(expect.objectContaining({ role: 'bus_owner' }), 'tok')
    expect(notify).toHaveBeenCalledWith(expect.stringContaining('BOW-1A2B3C4D'))
  })

  it('shows the server error and keeps the form', async () => {
    const user = userEvent.setup()
    routes['POST /api/bus-owner-registration/register'] = () => reply(409, { success: false, message: 'An organisation with this registration number or trade licence number is already registered. Contact support if you think this is a mistake.' })
    render(<BusOwnerRegistrationPage signedIn={false} user={null} navigate={() => {}} onRegistered={() => {}} notify={() => {}} />)
    // Jump straight to the last step by filling each one.
    await user.type(screen.getByLabelText(/^Organisation name/), 'Solo Owner')
    await user.click(screen.getByRole('radio', { name: /Individual Bus Owner/ }))
    await user.type(screen.getByLabelText(/^Office address/), 'Road 1, Mirpur')
    await user.type(screen.getByLabelText(/^Organisation phone number/), '01712345678')
    await user.type(screen.getByLabelText(/^Organisation email/), 'solo@x.test')
    await user.click(screen.getByRole('button', { name: /^Continue$/ }))
    await user.type(await screen.findByLabelText(/^Full name/), 'Solo Owner')
    await user.type(screen.getByLabelText(/^Phone number/), '01812345678')
    await user.type(screen.getByLabelText(/^Email address/), 'solo@x.test')
    await user.type(screen.getByLabelText(/^Designation/), 'Owner')
    await user.type(screen.getByLabelText(/^NID number/), '1234567890')
    await user.click(screen.getByRole('button', { name: /^Continue$/ }))
    await user.upload(await screen.findByLabelText(/^Representative identification document/), new File([new Uint8Array([1])], 'id.png', { type: 'image/png' }))
    await screen.findByText('Ready to upload')
    await user.click(screen.getByRole('button', { name: /^Continue$/ }))
    await user.type(await screen.findByLabelText(/^Sign-in email/), 'solo@x.test')
    await user.type(screen.getByLabelText(/^Password\s*$/), 'Owner2026')
    await user.type(screen.getByLabelText(/^Confirm password/), 'Owner2026')
    for (const box of screen.getAllByRole('checkbox')) await user.click(box)
    await user.click(screen.getByRole('button', { name: /Submit application/ }))
    expect((await screen.findByRole('alert')).textContent).toMatch(/already registered/)
    expect(screen.getByLabelText(/^Sign-in email/).value).toBe('solo@x.test')
  })
})

const ownerUser = { _id: 'u1', role: 'bus_owner', name: 'Rahim Ahmed' }
const statusOf = (verificationStatus, extra = {}) => ({
  registered: true, id: 'o1', applicationCode: 'BOW-1A2B3C4D', organizationName: 'Dhaka Metro Transport', organizationType: 'Transport Company',
  verificationStatus, rejectionReason: null, submittedAt: '2026-12-01T04:00:00Z', reviewedAt: null, nextStep: 'Next step text.',
  canUseOwnerArea: verificationStatus === 'APPROVED', documents: ['trade_license', 'representative_id'], ...extra,
})

describe('bus owner status page', () => {
  it('tells a pending owner to wait and does not open the owner area', async () => {
    routes['GET /api/bus-owner-registration/status'] = () => reply(200, { success: true, data: statusOf('PENDING') })
    render(<BusOwnerStatusPage token="t" user={ownerUser} signedIn openAuth={() => {}} navigate={() => {}} />)
    expect(await screen.findByText('Waiting for verification')).toBeTruthy()
    expect(screen.getByText('Please wait for admin verification')).toBeTruthy()
    expect(screen.getByText('BOW-1A2B3C4D')).toBeTruthy()
    expect(screen.queryByText('Bus owner area')).toBeNull()
    expect(calls.some((c) => c.path === '/api/bus-owner/dashboard')).toBe(false)
  })

  it('shows the admin’s reason to a rejected owner', async () => {
    routes['GET /api/bus-owner-registration/status'] = () => reply(200, { success: true, data: statusOf('REJECTED', { rejectionReason: 'Trade licence photo is unreadable.' }) })
    render(<BusOwnerStatusPage token="t" user={ownerUser} signedIn openAuth={() => {}} navigate={() => {}} />)
    expect(await screen.findByText('Trade licence photo is unreadable.')).toBeTruthy()
    expect(screen.getByText('Reason from the administrator')).toBeTruthy()
  })

  it('opens the owner area for an approved owner', async () => {
    routes['GET /api/bus-owner-registration/status'] = () => reply(200, { success: true, data: statusOf('APPROVED') })
    routes['GET /api/bus-owner/dashboard'] = () => reply(200, { success: true, data: {
      organizationName: 'Dhaka Metro Transport', officeAddress: 'House 5, Motijheel', organizationPhone: '01712345678', organizationEmail: 'office@metro.test',
      representativeName: 'Rahim Ahmed', representativeDesignation: 'Owner', tradeLicenseNumber: 'TRAD/DNCC/1234/2024', nidNumberMasked: '••••••6789',
    } })
    render(<BusOwnerStatusPage token="t" user={ownerUser} signedIn openAuth={() => {}} navigate={() => {}} />)
    expect(await screen.findByText('Bus owner area')).toBeTruthy()
    expect(await screen.findByText('House 5, Motijheel')).toBeTruthy()
    expect(screen.getByText('••••••6789')).toBeTruthy()
  })

  it('is only for bus owner accounts', () => {
    render(<BusOwnerStatusPage token="t" user={{ role: 'commuter' }} signedIn openAuth={() => {}} navigate={() => {}} />)
    expect(screen.getByText('This page is for bus owners')).toBeTruthy()
    expect(calls).toHaveLength(0)
  })
})

const application = (verificationStatus = 'PENDING') => ({
  id: 'o1', userId: 'u1', applicationCode: 'BOW-1A2B3C4D', accountEmail: 'owner@metro.test',
  organizationName: 'Dhaka Metro Transport', organizationType: 'Transport Company', registrationNumber: null, tradeLicenseNumber: 'TRAD/DNCC/1234/2024',
  officeAddress: 'House 5, Motijheel', organizationPhone: '01712345678', organizationEmail: 'office@metro.test',
  representativeName: 'Rahim Ahmed', representativePhone: '01812345678', representativeEmail: 'rahim@metro.test', representativeDesignation: 'Owner',
  nidNumberMasked: '••••••6789', verificationStatus, rejectionReason: verificationStatus === 'REJECTED' ? 'Unreadable licence.' : null,
  submittedAt: '2026-12-01T04:00:00Z', reviewedAt: null, allowedActions: verificationStatus === 'PENDING' ? ['APPROVED', 'REJECTED'] : [],
  documents: [{ type: 'trade_license', contentType: 'image/png', fileSize: 10, uploadedAt: '2026-12-01T04:00:00Z', url: '/api/admin/bus-owners/u1/documents/trade_license' }],
  history: [{ id: 'h1', previousStatus: null, newStatus: 'PENDING', reason: 'Application submitted.', createdAt: '2026-12-01T04:00:00Z', byAdmin: false }],
})

describe('admin bus owner verification', () => {
  it('lists applications with counts and opens one', async () => {
    const user = userEvent.setup()
    const navigate = vi.fn()
    routes['GET /api/admin/bus-owners/statistics'] = () => reply(200, { success: true, data: { total: 3, pending: 1, approved: 1, rejected: 1 } })
    routes['GET /api/admin/bus-owners'] = () => reply(200, { success: true, total: 1, totalPages: 1, data: [{
      userId: 'u1', applicationCode: 'BOW-1A2B3C4D', organizationName: 'Dhaka Metro Transport', organizationType: 'Transport Company',
      representativeName: 'Rahim Ahmed', email: 'owner@metro.test', verificationStatus: 'PENDING', submittedAt: '2026-12-01T04:00:00Z',
    }] })
    render(<AdminBusOwnerVerificationPage token="t" signedIn isAdmin openAuth={() => {}} navigate={navigate} />)
    expect(await screen.findByText('Dhaka Metro Transport')).toBeTruthy()
    await user.click(screen.getByRole('button', { name: /View details for Dhaka Metro Transport/ }))
    expect(navigate).toHaveBeenCalledWith('Bus owner application', { route: 'u1' })
  })

  it('approves after a confirmation', async () => {
    const user = userEvent.setup()
    const notify = vi.fn()
    routes['GET /api/admin/bus-owners/u1'] = () => reply(200, { success: true, data: application() })
    routes['GET /api/admin/bus-owners/u1/documents/trade_license'] = () => Promise.resolve(new Response(new Blob(['x'], { type: 'image/png' }), { status: 200 }))
    routes['PUT /api/admin/bus-owners/u1/approve'] = () => reply(200, { success: true, message: 'Bus owner approved. They were notified.', data: application('APPROVED') })
    render(<AdminBusOwnerApplicationPage userId="u1" token="t" signedIn isAdmin openAuth={() => {}} navigate={() => {}} notify={notify} />)
    expect(await screen.findByText('••••••6789')).toBeTruthy()
    await user.click(screen.getByRole('button', { name: /Approve bus owner/ }))
    await user.click(screen.getByRole('button', { name: /Yes, approve/ }))
    expect(await screen.findByText('This bus owner is approved.')).toBeTruthy()
    expect(notify).toHaveBeenCalledWith('Bus owner approved. They were notified.')
  })

  it('needs a reason to reject', async () => {
    const user = userEvent.setup()
    routes['GET /api/admin/bus-owners/u1'] = () => reply(200, { success: true, data: application() })
    routes['PUT /api/admin/bus-owners/u1/reject'] = ({ body }) => reply(200, { success: true, message: 'Application rejected. The bus owner was notified.', data: { ...application('REJECTED'), rejectionReason: body.reason } })
    render(<AdminBusOwnerApplicationPage userId="u1" token="t" signedIn isAdmin openAuth={() => {}} navigate={() => {}} notify={() => {}} />)
    await user.click(await screen.findByRole('button', { name: /Reject application/ }))
    await user.click(screen.getByRole('button', { name: /^Continue$/ }))
    expect(screen.getByText('Write a reason of at least 5 characters.')).toBeTruthy()
    await user.type(screen.getByLabelText(/^Reason/), 'Licence photo is blurry.')
    await user.click(screen.getByRole('button', { name: /^Continue$/ }))
    await user.click(screen.getByRole('button', { name: /Yes, reject/ }))
    expect(await screen.findByText('Licence photo is blurry.')).toBeTruthy()
    expect(calls.find((c) => c.method === 'PUT').body).toEqual({ reason: 'Licence photo is blurry.' })
  })

  it('keeps non-admins out', () => {
    render(<AdminBusOwnerVerificationPage token="t" signedIn isAdmin={false} openAuth={() => {}} navigate={() => {}} />)
    expect(screen.getByText('Admins only')).toBeTruthy()
    expect(calls).toHaveLength(0)
  })
})
