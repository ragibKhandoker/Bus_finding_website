import React from 'react'
import { FileText, ShieldCheck } from 'lucide-react'
import { t } from '../../models/i18n'

const UPDATED = '9 December 2026'

// One section of a legal page: a heading and its paragraphs or list items.
function Section({ title, children }) {
  return <section className="lg-section"><h2>{title}</h2>{children}</section>
}

function LegalLayout({ icon: Icon, eyebrow, title, intro, navigate, children }) {
  return <div className="page inner-page dv-page lg-page">
    <header className="lg-head">
      <span className="dv-eyebrow"><Icon size={14} /> {t(eyebrow)}</span>
      <h1>{t(title)}</h1>
      <p>{intro}</p>
      <small>{t('Last updated')}: {UPDATED}</small>
    </header>
    <article className="lg-body">{children}
      <Section title="Contact us">
        <p>Questions about this page, or a request to see, correct or delete your data: use <button type="button" className="dv-link" onClick={() => navigate('Support')}>Contact admin</button> in the app.</p>
      </Section>
    </article>
  </div>
}

// /privacy: what SmartCommute Dhaka collects, why, and the user's choices. Linked from the Google sign-in consent
// screen, so it must stay public (no sign-in needed) and describe the Google sign-in data too.
export function PrivacyPolicyPage({ navigate }) {
  return <LegalLayout icon={ShieldCheck} eyebrow="PRIVACY POLICY" title="Privacy Policy" navigate={navigate}
    intro="SmartCommute Dhaka helps people in Dhaka find buses, follow them live, share rides and book pickups. This page explains what information we collect and how we use it.">
    <Section title="Information we collect">
      <ul>
        <li><b>Account details:</b> your name, email address, password (stored only as a secure hash), gender and, if you add it, your phone number and profile picture.</li>
        <li><b>Google sign-in:</b> if you choose “Continue with Google”, Google shares your name, email address, Google account ID and profile picture with us. We do not receive your Google password and we do not access your Gmail, contacts, files or any other Google data.</li>
        <li><b>Driver and bus owner applications:</b> licence, national ID (NID) and organisation details and document photos. NID and licence numbers are encrypted, and documents are stored privately; only administrators can view them to verify you.</li>
        <li><b>Location:</b> only when you allow it, for example to find nearby stops, to follow a trip or, for drivers, to share a bus’s live position while on duty.</li>
        <li><b>Activity in the app:</b> trips, bookings, ride shares, reviews, reports, messages and favourites you create.</li>
      </ul>
    </Section>
    <Section title="How we use it">
      <ul>
        <li>To create your account, sign you in and keep your account secure.</li>
        <li>To provide the features you use: bus search, live tracking, bookings, ride sharing, messages and notifications.</li>
        <li>To verify drivers and bus owners before their accounts are activated.</li>
        <li>To answer support requests and keep the service safe from misuse.</li>
      </ul>
      <p>We do not sell your personal information and we do not use it for advertising.</p>
    </Section>
    <Section title="Sharing">
      <p>Other users see only what a feature needs, such as your name on a ride share or a driver’s bus position during a trip. Administrators can see account and application details to run and verify the service. Our hosting and database providers store the data for us. We share information with authorities only when the law requires it.</p>
    </Section>
    <Section title="Keeping and deleting data">
      <p>We keep your information while your account is active. You can change your profile at any time, and you can ask us to delete your account and its data through Contact admin. Google sign-in access can also be removed at any time from your Google Account’s security settings.</p>
    </Section>
    <Section title="Security">
      <p>Connections are encrypted (HTTPS), passwords are hashed, and sensitive numbers are encrypted at rest. No system is perfectly secure, so please use a strong password and keep it private.</p>
    </Section>
    <Section title="Changes">
      <p>If this policy changes, the new version will be posted on this page with a new date.</p>
    </Section>
  </LegalLayout>
}

// /terms: the rules for using SmartCommute Dhaka. Public, like the privacy policy.
export function TermsOfServicePage({ navigate }) {
  return <LegalLayout icon={FileText} eyebrow="TERMS OF SERVICE" title="Terms of Service" navigate={navigate}
    intro="By creating an account or using SmartCommute Dhaka you agree to these terms.">
    <Section title="Using the service">
      <ul>
        <li>Give true information when you sign up, and keep your password private. You are responsible for what happens under your account.</li>
        <li>Drivers and bus owners must provide genuine documents. Accounts with false documents are rejected or closed.</li>
        <li>Do not misuse the service: no false reports, harassment, spam, or attempts to break or overload the app.</li>
      </ul>
    </Section>
    <Section title="Bus information">
      <p>Routes, fares, timings and live positions come from operators, drivers and other users, and can be late or wrong. Use them as a guide, and follow official notices and the bus crew on the road.</p>
    </Section>
    <Section title="Bookings, rides and payments">
      <p>Pickup bookings and ride shares are arrangements between passengers, drivers and other riders. Fares shown in the app are paid as described there, for example in cash when you board.</p>
    </Section>
    <Section title="Accounts">
      <p>We may suspend or close accounts that break these terms. You can stop using the service and ask us to delete your account at any time.</p>
    </Section>
    <Section title="Liability">
      <p>The service is provided as it is. To the extent the law allows, SmartCommute Dhaka is not responsible for delays, missed buses or losses arising from using the information in the app.</p>
    </Section>
    <Section title="Changes">
      <p>We may update these terms; the new version will be posted on this page with a new date. Continuing to use the service means you accept it.</p>
    </Section>
  </LegalLayout>
}
