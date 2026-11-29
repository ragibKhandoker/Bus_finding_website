import React from 'react'
import { ArrowRight, ShieldCheck } from 'lucide-react'
import { t } from '../../models/i18n'

// Small building blocks shared by many pages (styled in styles/more.css). They live here, not in a page file, so a
// page that uses them does not pull another page's code into its download.
export function Heading({ icon: Icon, eyebrow, title, subtitle }) {
  return <header className="extra-heading"><span><Icon size={20} /></span><div><small>{eyebrow}</small><h1>{title}</h1><p>{subtitle}</p></div></header>
}
export function Feedback({ error, success }) {
  return <>{error && <div className="extra-feedback error">{error}</div>}{success && <div className="extra-feedback success">{success}</div>}</>
}
export function Loading({ label = 'Loading…' }) { return <div className="extra-loading"><i />{t(label)}</div> }
export function RequireSignIn({ openAuth }) { return <div className="extra-panel sign-in-panel"><ShieldCheck size={22} /><div><b>{t('Sign in to continue')}</b><p>{t('This feature uses your SmartCommute account.')}</p></div><button className="extra-button" onClick={openAuth}>{t('Sign in')} <ArrowRight size={14} /></button></div> }
