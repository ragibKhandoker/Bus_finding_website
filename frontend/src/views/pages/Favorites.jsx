import React from 'react'
import { Heart } from 'lucide-react'
import { formatNumber, t } from '../../models/i18n'

export { errorText } from '../../models/messages'
export { busIdOf } from '../../models/favorites'
export { addFavorite } from '../../models/favorites'
export { removeFavorite } from '../../models/favorites'
export { useFavoriteBuses } from '../../controllers/useFavorites'
export { useFavoriteStatus } from '../../controllers/useFavorites'

// Favourite buses: the heart button shared by the bus cards and the route page. The server takes the user from the token, so nothing here sends a user id.

export const money = (value) => `৳${formatNumber(value)}`

// Outline heart when not saved, filled when saved, a spinner while the request runs. unavailable: a bus outside
// Dhaka City, which the server will not save; the heart still shows (dimmed) and a click says why instead of saving.
export const OUTSIDE_CITY_FAVOURITE = 'Favourite buses are for routes inside Dhaka City.'
export function FavoriteButton({ active, pending, onClick, withLabel = false, className = '', unavailable = false, onUnavailable }) {
  const label = unavailable ? t(OUTSIDE_CITY_FAVOURITE) : active ? t('Remove from favourite buses') : t('Add to favourite buses')
  return <button type="button" className={`favorite${active ? ' saved' : ''}${unavailable ? ' unavailable' : ''}${withLabel ? ' with-label' : ''} ${className}`.trim()}
    onClick={unavailable ? onUnavailable : onClick} disabled={pending} aria-pressed={unavailable ? undefined : active} aria-disabled={unavailable || undefined}
    aria-busy={pending} aria-label={label} title={label}>
    {pending ? <span className="favorite-spinner" aria-hidden="true" /> : <Heart size={17} fill={active ? 'currentColor' : 'none'} aria-hidden="true" />}
    {withLabel && <span>{unavailable ? t('Dhaka City buses only') : active ? t('Saved to favourites') : t('Save to favourites')}</span>}
  </button>
}

// The Favourite buses page is the Smart Favourite Bus dashboard (FavouriteDashboard.jsx).
