import React, { useEffect, useRef, useState } from 'react'
import { getLang, t } from '../../models/i18n'

// The OAuth client ID of the "SmartCommute" Google Cloud project. It is public (it is in every page that shows the
// button); VITE_GOOGLE_CLIENT_ID overrides it for another project.
export const GOOGLE_CLIENT_ID = (import.meta.env.VITE_GOOGLE_CLIENT_ID || '688497769751-p0il6gpqlund90b3ufjn27hk76hgs6n3.apps.googleusercontent.com').trim()

const SCRIPT_URL = 'https://accounts.google.com/gsi/client'
let loading = null

// Loads Google Identity Services once for the whole app.
function loadGoogle() {
  if (window.google?.accounts?.id) return Promise.resolve(window.google)
  if (!loading) {
    loading = new Promise((resolve, reject) => {
      const script = document.createElement('script')
      script.src = `${SCRIPT_URL}?hl=${getLang() === 'bn' ? 'bn' : 'en'}`
      script.async = true
      script.defer = true
      script.onload = () => (window.google?.accounts?.id ? resolve(window.google) : reject(new Error('Google sign-in did not load.')))
      script.onerror = () => { loading = null; reject(new Error('Google sign-in did not load.')) }
      document.head.appendChild(script)
    })
  }
  return loading
}

const GoogleLogo = () => <svg className="google-auth-logo" viewBox="0 0 48 48" width="18" height="18" aria-hidden="true">
  <path fill="#FFC107" d="M43.6 20.5H42V20H24v8h11.3C33.7 32.7 29.2 36 24 36c-6.6 0-12-5.4-12-12s5.4-12 12-12c3.1 0 5.8 1.2 7.9 3.1l5.7-5.7C34 6.1 29.3 4 24 4 12.9 4 4 12.9 4 24s8.9 20 20 20 20-8.9 20-20c0-1.3-.1-2.4-.4-3.5z" />
  <path fill="#FF3D00" d="M6.3 14.7l6.6 4.8C14.7 15.1 19 12 24 12c3.1 0 5.8 1.2 7.9 3.1l5.7-5.7C34 6.1 29.3 4 24 4 16.3 4 9.7 8.3 6.3 14.7z" />
  <path fill="#4CAF50" d="M24 44c5.2 0 9.9-2 13.4-5.2l-6.2-5.2C29.2 35.1 26.7 36 24 36c-5.2 0-9.6-3.3-11.3-8l-6.5 5C9.5 39.6 16.2 44 24 44z" />
  <path fill="#1976D2" d="M43.6 20.5H42V20H24v8h11.3c-.8 2.2-2.2 4.2-4.1 5.6l6.2 5.2C37 39.2 44 34 44 24c0-1.3-.1-2.4-.4-3.5z" />
</svg>

// "Continue with Google". Pressing it lets the person pick any Google account, and Google hands back an ID token
// (onCredential) that the server checks. Without onCredential nothing is shown.
// Google's own button turns into "Continue as <name>" whenever the browser is signed in to Google, so it sits
// invisibly over our plain "Continue with Google" face: the face is what is seen, Google's button gets the press.
// below: the button sits under the form, with the "or" line above it. signIn: "Sign in with Google" wording.
export function GoogleContinueButton({ onCredential, orText = 'or', below = false, signIn = false, disabled = false }) {
  const holder = useRef(null)
  const callback = useRef(onCredential)
  callback.current = onCredential
  const [failed, setFailed] = useState(false)

  useEffect(() => {
    if (!onCredential || !GOOGLE_CLIENT_ID) return undefined
    let gone = false
    loadGoogle().then((google) => {
      if (gone || !holder.current) return
      google.accounts.id.initialize({
        client_id: GOOGLE_CLIENT_ID,
        callback: (response) => response?.credential && callback.current?.(response.credential),
        ux_mode: 'popup',
        context: signIn ? 'signin' : 'signup',
        itp_support: true,
      })
      holder.current.innerHTML = ''
      google.accounts.id.renderButton(holder.current, {
        type: 'standard', theme: 'outline', size: 'large', shape: 'rectangular', logo_alignment: 'center',
        text: signIn ? 'signin_with' : 'continue_with',
        width: Math.max(200, Math.min(400, Math.round(holder.current.getBoundingClientRect().width) || 320)),
        locale: getLang() === 'bn' ? 'bn' : 'en_US',
      })
    }).catch(() => { if (!gone) setFailed(true) })
    return () => { gone = true }
  }, [Boolean(onCredential), signIn, getLang()])

  if (!onCredential || !GOOGLE_CLIENT_ID) return null
  const or = <div className="google-auth-or"><span>{t(orText)}</span></div>
  return <div className={`google-auth${below ? ' is-below' : ''}${disabled ? ' is-busy' : ''}`}>
    {below && or}
    <div className="google-auth-face">
      <span className="google-auth-button" aria-hidden="true"><GoogleLogo /><span>{t(signIn ? 'Sign in with Google' : 'Continue with Google')}</span></span>
      <div className="google-auth-slot" ref={holder} aria-label={t(signIn ? 'Sign in with Google' : 'Continue with Google')} />
    </div>
    {failed && <p className="google-auth-note" role="status">{t('Google sign-in could not load. Check your connection and reload the page.')}</p>}
    {!below && or}
  </div>
}
