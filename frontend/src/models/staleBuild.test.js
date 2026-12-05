import { afterEach, describe, expect, it, vi } from 'vitest'
import { isStaleBuildError, reloadForNewVersion } from './staleBuild'

describe('stale build errors', () => {
  afterEach(() => { sessionStorage.clear(); vi.restoreAllMocks() })

  it('recognises a page file that could not be loaded', () => {
    expect(isStaleBuildError(new TypeError('Failed to fetch dynamically imported module: https://x/assets/Page-abc.js'))).toBe(true)
    expect(isStaleBuildError(new TypeError('Importing a module script failed.'))).toBe(true)
    expect(isStaleBuildError(new Error('Unable to preload CSS for /assets/a.css'))).toBe(true)
    expect(isStaleBuildError(new TypeError("Cannot read properties of undefined (reading 'map')"))).toBe(false)
  })

  it('reloads once, then not again within a minute', () => {
    const reload = vi.fn()
    vi.spyOn(window, 'location', 'get').mockReturnValue({ ...window.location, reload })
    expect(reloadForNewVersion()).toBe(true)
    expect(reloadForNewVersion()).toBe(false)
    expect(reload).toHaveBeenCalledTimes(1)
  })
})
