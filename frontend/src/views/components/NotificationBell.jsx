import React from 'react'
import { Bell } from 'lucide-react'
import { formatNumber, t } from '../../models/i18n'

// The bell in the top bar. Kept apart from the Notifications page, so the first screen does not download the page.
export const badgeText = (count) => count > 99 ? '99+' : formatNumber(count)

export function NotificationBell({ count, onOpen }) {
  const label = count ? t('Notifications, {count} unread', { count }) : t('Notifications')
  return <button type="button" className="icon-button notification-bell" onClick={onOpen} title={label} aria-label={label}>
    <Bell size={18} aria-hidden="true" />
    {count > 0 && <span className="notification-badge" data-testid="unread-badge">{badgeText(count)}</span>}
  </button>
}
