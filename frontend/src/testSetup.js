import { afterEach } from 'vitest'
import { clearPersistentState } from './controllers/usePersistentState'
import { loadBangla } from './models/i18n'
import { configure } from '@testing-library/react'

// Pages load on demand, which can take more than the default second while the whole suite runs at once.
configure({ asyncUtilTimeout: 5000 })

// The app downloads the Bangla text on demand (see main.jsx); tests have it from the start.
await loadBangla()

// Pages keep half-done work in sessionStorage (usePersistentState). Each test starts without what an earlier
// test left behind.
afterEach(() => clearPersistentState())
