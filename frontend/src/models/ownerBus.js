// A verified bus owner's own buses: calls to the server, form constants and the same rules the server applies
// (checked here first only for quick feedback; the server checks everything again, and decides whose bus it is).
import { apiRequest } from './api'
import { t } from './i18n'

const BUSES = '/api/bus-owner/buses'
const send = (method, path, token, body) => apiRequest(path, { token, method, ...(body === undefined ? {} : { body: JSON.stringify(body) }) })
const query = (params) => new URLSearchParams(Object.fromEntries(Object.entries(params).filter(([, v]) => v !== '' && v !== null && v !== undefined)))

export const ownerBusApi = {
  list: (filters, token) => apiRequest(`${BUSES}?${query(filters)}`, { token }),
  get: (id, token) => apiRequest(`${BUSES}/${id}`, { token }),
  add: (body, token) => send('POST', BUSES, token, body),
  update: (id, body, token) => send('PUT', `${BUSES}/${id}`, token, body),
  remove: (id, token) => send('DELETE', `${BUSES}/${id}`, token),
}

export const MAX_CAPACITY = 150
// The bus description is short: at most this many characters (the server checks the same).
export const MAX_DESCRIPTION = 260
export const FIRST_YEAR = 1970
export const BUS_TYPES = ['AC', 'Non-AC']
export const BUS_STATUSES = ['ACTIVE', 'INACTIVE']
export const BUS_STATUS_LABELS = { ACTIVE: 'Active', INACTIVE: 'Inactive' }

export const BUS_DOCUMENTS = [
  { type: 'registration_certificate', label: 'Registration certificate', hint: 'The BRTA registration certificate (blue book).', required: true },
  { type: 'fitness_certificate', label: 'Fitness certificate', hint: 'The current BRTA fitness certificate.' },
  { type: 'route_permit', label: 'Route permit', hint: 'The permit for the route the bus runs on.' },
  { type: 'other', label: 'Other document', hint: 'Insurance, tax token or another paper.' },
]

export const emptyBus = () => ({
  registrationNumber: '', model: '', capacity: '', busType: '', status: 'ACTIVE', manufacturingYear: '', description: '',
  // Newly chosen files: { data (data URL), name, size }. Files already stored are not here.
  image: undefined, documents: {}, removedDocuments: [],
})

export const busToForm = (bus) => ({
  ...emptyBus(), registrationNumber: bus.registrationNumber, model: bus.model, capacity: String(bus.capacity), busType: bus.busType,
  status: bus.status, manufacturingYear: bus.manufacturingYear ? String(bus.manufacturingYear) : '', description: bus.description || '',
})

// Letters, digits, spaces, '-', '/' and '.', in English or Bangla.
const PLATE = /^[\p{L}\p{M}\p{Nd}‌‍ /.-]+$/u

// Problems by field name; empty when the form is complete. saved: the bus being edited (its files are kept).
export function busProblems(f, saved = null, year = new Date().getFullYear()) {
  const p = {}
  const plate = f.registrationNumber.trim()
  if (!plate) p.registrationNumber = t('Enter the bus registration number.')
  else if (plate.length > 40 || !PLATE.test(plate) || !/\p{Nd}/u.test(plate) || plate.replace(/[^\p{L}\p{M}\p{Nd}]/gu, '').length < 4) {
    p.registrationNumber = t('Enter the registration number as on the number plate, like Dhaka Metro-Ba 11-1234.')
  }
  if (f.model.trim().length < 2) p.model = t('Enter the bus model (2 to 100 characters).')
  const seats = Number(f.capacity)
  if (!String(f.capacity).trim() || !Number.isInteger(seats) || seats < 1 || seats > MAX_CAPACITY) {
    p.capacity = t('Capacity must be a whole number of seats from 1 to {max}.', { max: MAX_CAPACITY })
  }
  if (!BUS_TYPES.includes(f.busType)) p.busType = t('Choose the bus type: AC or Non-AC.')
  if (String(f.manufacturingYear).trim()) {
    const made = Number(f.manufacturingYear)
    if (!Number.isInteger(made) || made < FIRST_YEAR || made > year + 1) {
      p.manufacturingYear = t('Manufacturing year must be between {from} and {to}.', { from: FIRST_YEAR, to: year + 1 })
    }
  }
  if (!f.image && !saved) p.image = t('Upload a photo of the bus.')
  BUS_DOCUMENTS.filter((d) => d.required).forEach((d) => {
    if (!f.documents[d.type] && !saved?.documents.some((s) => s.type === d.type)) p[d.type] = t('Upload the {doc}.', { doc: t(d.label).toLowerCase() })
  })
  return p
}

export const toBusBody = (f) => ({
  registrationNumber: f.registrationNumber.trim(), model: f.model.trim(), capacity: Number(f.capacity), busType: f.busType, status: f.status,
  manufacturingYear: String(f.manufacturingYear).trim() ? Number(f.manufacturingYear) : null, description: f.description.trim() || null,
  image: f.image?.data || null,
  documents: Object.fromEntries(Object.entries(f.documents).filter(([, d]) => d?.data).map(([type, d]) => [type, d.data])),
  removedDocuments: f.removedDocuments,
})
