// Bus owner / transport owner registration: calls to the server, form constants and the same rules the server
// applies (checked here first only for quick feedback; the server checks everything again).
import { apiBlob, apiRequest } from './api'
import { t } from './i18n'
import { normalizePhone, passwordRules } from './driver'

const send = (method, path, token, body) => apiRequest(path, { token, method, ...(body === undefined ? {} : { body: JSON.stringify(body) }) })
const query = (params) => new URLSearchParams(Object.fromEntries(Object.entries(params).filter(([, v]) => v !== '' && v !== null && v !== undefined)))

export const busOwnerApi = {
  register: (body) => send('POST', '/api/bus-owner-registration/register', undefined, body),
  // The application, for a bus owner whose account was made with the basic sign-up form.
  complete: (body, token) => send('POST', '/api/bus-owner-registration/complete', token, body),
  status: (token) => apiRequest('/api/bus-owner-registration/status', { token }),
  myApplication: (token) => apiRequest('/api/bus-owner-registration/my-application', { token }),
  // Only for approved owners; pending and rejected owners get 403.
  dashboard: (token) => apiRequest('/api/bus-owner/dashboard', { token }),
}

export const adminBusOwnerApi = {
  list: (filters, token) => apiRequest(`/api/admin/bus-owners?${query(filters)}`, { token }),
  stats: (token) => apiRequest('/api/admin/bus-owners/statistics', { token }),
  get: (userId, token) => apiRequest(`/api/admin/bus-owners/${userId}`, { token }),
  // Documents are private: fetched with the admin's token and shown from memory, never by a public link.
  document: (url, token) => apiBlob(url, { token }),
  approve: (userId, token) => send('PUT', `/api/admin/bus-owners/${userId}/approve`, token, {}),
  reject: (userId, reason, token) => send('PUT', `/api/admin/bus-owners/${userId}/reject`, token, { reason }),
}

export const OWNER_STATUSES = ['PENDING', 'APPROVED', 'REJECTED']
export const OWNER_STATUS_LABELS = { PENDING: 'Pending', APPROVED: 'Approved', REJECTED: 'Rejected' }

export const ORGANIZATION_TYPES = [
  { value: 'Individual Bus Owner', text: 'You own one or more buses yourself.' },
  { value: 'Transport Company', text: 'A registered company that runs buses.' },
  { value: "Bus Owners' Association", text: 'An association or samity of bus owners.' },
]
// A company or association must give its trade licence number; an individual owner may not have one.
export const needsTradeLicense = (type) => type === 'Transport Company' || type === "Bus Owners' Association"

export const OWNER_DOCUMENTS = [
  { type: 'trade_license', label: 'Trade licence document', hint: 'Needed when you enter a trade licence number.' },
  { type: 'registration_certificate', label: 'Organisation registration certificate', hint: 'Needed when you enter a registration number.' },
  { type: 'representative_id', label: 'Representative identification document', hint: 'Front of the representative’s NID (or passport photo page).' },
  { type: 'organization_logo', label: 'Organisation logo', hint: 'Optional. Shown to admins with your application.' },
]
export const OWNER_DOCUMENT_LABELS = Object.fromEntries(OWNER_DOCUMENTS.map((d) => [d.type, d.label]))

// Which documents must be uploaded for the numbers entered (the server applies the same rule).
export function requiredDocuments(f) {
  const required = ['representative_id']
  if (f.tradeLicenseNumber.trim()) required.push('trade_license')
  if (f.registrationNumber.trim()) required.push('registration_certificate')
  return required
}

export const OWNER_STEPS = [
  { id: 'organization', title: 'Organisation', long: 'Organisation information' },
  { id: 'representative', title: 'Representative', long: 'Authorised representative' },
  { id: 'documents', title: 'Documents', long: 'Document upload' },
  { id: 'account', title: 'Account', long: 'Account & review' },
]

export const emptyOwnerApplication = () => ({
  organizationName: '', organizationType: '', registrationNumber: '', tradeLicenseNumber: '', officeAddress: '',
  organizationPhone: '', organizationEmail: '',
  representativeName: '', representativePhone: '', representativeEmail: '', representativeDesignation: '', nidNumber: '',
  email: '', password: '', confirmPassword: '',
  confirmAccuracy: false, acceptTerms: false,
  // type → { data (data URL), name, size }
  documents: {},
})

const EMAIL = /^[^@\s]+@[^@\s]+\.[^@\s]+$/
const NUMBER = /^[A-Z0-9][A-Z0-9/]{1,38}[A-Z0-9]$/
const clean = (value) => String(value || '').replace(/[\s-]/g, '').toUpperCase()

// Problems in one step, by field name. Empty when the step is complete.
// withAccount: the sign-in email and password are part of the form (registering without an account).
export function ownerStepProblems(step, f, withAccount = true) {
  const p = {}
  if (step === 'organization') {
    if (f.organizationName.trim().length < 2) p.organizationName = t('Enter the organisation name.')
    if (!ORGANIZATION_TYPES.some((o) => o.value === f.organizationType)) p.organizationType = t('Choose the organisation type.')
    if (f.registrationNumber.trim() && !NUMBER.test(clean(f.registrationNumber))) p.registrationNumber = t('Use 3 to 40 letters and digits, or leave it empty.')
    if (!f.tradeLicenseNumber.trim()) {
      if (needsTradeLicense(f.organizationType)) p.tradeLicenseNumber = t('A company or association must enter its trade licence number.')
    } else if (!NUMBER.test(clean(f.tradeLicenseNumber))) p.tradeLicenseNumber = t('Use 3 to 40 letters and digits, as printed on the licence.')
    if (f.officeAddress.trim().length < 5) p.officeAddress = t('Enter the office address (at least 5 characters).')
    if (!normalizePhone(f.organizationPhone)) p.organizationPhone = t('Enter a valid Bangladesh mobile number, like 01712-345678.')
    if (!EMAIL.test(f.organizationEmail.trim())) p.organizationEmail = t('Please enter a valid email address.')
  }
  if (step === 'representative') {
    if (f.representativeName.trim().length < 2) p.representativeName = t('Enter the representative’s full name.')
    if (!normalizePhone(f.representativePhone)) p.representativePhone = t('Enter a valid Bangladesh mobile number, like 01712-345678.')
    if (!EMAIL.test(f.representativeEmail.trim())) p.representativeEmail = t('Please enter a valid email address.')
    if (f.representativeDesignation.trim().length < 2) p.representativeDesignation = t('Enter the designation, like Owner or Managing Director.')
    const nid = clean(f.nidNumber)
    if (!nid) p.nidNumber = t('Enter the representative’s NID number.')
    else if (!/^(\d{10}|\d{13}|\d{17})$/.test(nid)) p.nidNumber = t('Enter a valid NID number (10, 13 or 17 digits).')
  }
  if (step === 'documents') {
    requiredDocuments(f).forEach((type) => { if (!f.documents[type]) p[type] = t('Upload the {doc}.', { doc: t(OWNER_DOCUMENT_LABELS[type]).toLowerCase() }) })
  }
  if (step === 'account') {
    if (withAccount && !EMAIL.test(f.email.trim())) p.email = t('Please enter a valid email address.')
    if (withAccount && passwordRules(f.password).some((r) => !r.ok)) p.password = t('Use at least 8 characters with a letter and a number.')
    if (withAccount && (f.confirmPassword !== f.password || !f.confirmPassword)) p.confirmPassword = t('Passwords do not match.')
    if (!f.confirmAccuracy || !f.acceptTerms) p.consent = t('Tick both declarations to submit.')
  }
  return p
}

export const toOwnerRegistrationBody = (f) => {
  const required = requiredDocuments(f)
  return {
    organizationName: f.organizationName.trim(), organizationType: f.organizationType,
    registrationNumber: f.registrationNumber.trim() || null, tradeLicenseNumber: f.tradeLicenseNumber.trim() || null,
    officeAddress: f.officeAddress.trim(), organizationPhone: f.organizationPhone.trim(), organizationEmail: f.organizationEmail.trim(),
    representativeName: f.representativeName.trim(), representativePhone: f.representativePhone.trim(), representativeEmail: f.representativeEmail.trim(),
    representativeDesignation: f.representativeDesignation.trim(), nidNumber: f.nidNumber.trim(),
    email: f.email.trim(), password: f.password, confirmPassword: f.confirmPassword,
    confirmAccuracy: f.confirmAccuracy, acceptTerms: f.acceptTerms,
    // A certificate or licence picked and then made unnecessary (its number cleared) is not sent.
    documents: Object.fromEntries(Object.entries(f.documents)
      .filter(([type, d]) => d?.data && (required.includes(type) || type === 'organization_logo'))
      .map(([type, d]) => [type, d.data])),
  }
}
