// Photos of bus routes. A route's page shows only the photo an admin uploaded (GET /bus/photos lists them,
// GET /bus/{id}/photo serves one); a route without one shows no photo to visitors (components/BusPhoto).
import { API_BASE, apiRequest } from './api'

// Uploaded photos, fetched once per tab and shared by every route page.
let uploaded = null
// Drops the cached list (tests use it; the page reloads with { fresh: true } after a change instead).
export const forgetUploadedPhotos = () => { uploaded = null }
export function loadUploadedPhotos({ fresh = false } = {}) {
  if (!uploaded || fresh) {
    uploaded = apiRequest('/bus/photos')
      .then((data) => new Map((data.data || []).map((photo) => [photo.busId, { ...photo, url: `${API_BASE}${photo.url}` }])))
      .catch((error) => { uploaded = null; throw error })
  }
  return uploaded
}

export const busPhotoApi = {
  save: (busId, image, credit, token) => apiRequest(`/admin/buses/${busId}/photo`, { method: 'PUT', token, body: JSON.stringify({ image, credit: credit || null }) }),
  remove: (busId, token) => apiRequest(`/admin/buses/${busId}/photo`, { method: 'DELETE', token }),
}

// Reads a picked file and returns it as a JPEG data URL no wider than maxSide, so phone photos (often 5–10 MB)
// upload quickly and stay well under the server's limit.
export function prepareUpload(file, maxSide = 1600) {
  return new Promise((resolve, reject) => {
    if (!/^image\/(jpeg|png|webp)$/.test(file?.type || '')) { reject(new Error('Choose a JPEG, PNG or WebP image.')); return }
    const url = URL.createObjectURL(file)
    const img = new Image()
    img.onload = () => {
      const scale = Math.min(1, maxSide / Math.max(img.naturalWidth, img.naturalHeight))
      const canvas = document.createElement('canvas')
      canvas.width = Math.round(img.naturalWidth * scale)
      canvas.height = Math.round(img.naturalHeight * scale)
      canvas.getContext('2d').drawImage(img, 0, 0, canvas.width, canvas.height)
      URL.revokeObjectURL(url)
      resolve(canvas.toDataURL('image/jpeg', 0.86))
    }
    img.onerror = () => { URL.revokeObjectURL(url); reject(new Error('That image could not be read.')) }
    img.src = url
  })
}
