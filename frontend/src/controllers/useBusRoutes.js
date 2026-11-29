import { useCallback, useEffect, useState } from 'react'
import { fetchBusRoutes, routesCache, routesFresh } from '../models/busRoutes'
import { whenPageShown } from '../models/pageShown'

// Every route with its stops, from the database. status: 'loading', 'ready' or 'error'.
// afterFirstView: wait until the page is on screen before downloading (the home page's figures are not what people
// came to see first, and the list is large); a copy kept from an earlier visit still shows at once.
export function useBusRoutes({ afterFirstView = false } = {}) {
  const [routes, setRoutes] = useState(() => routesCache ? { status: 'ready', buses: routesCache } : { status: 'loading' })
  const load = useCallback(() => {
    if (routesFresh) { setRoutes({ status: 'ready', buses: routesCache }); return }
    if (!routesCache) setRoutes({ status: 'loading' })
    fetchBusRoutes()
      .then((buses) => setRoutes({ status: 'ready', buses }))
      .catch(() => { if (!routesCache) setRoutes({ status: 'error' }) })
  }, [])
  useEffect(() => {
    if (!afterFirstView) { load(); return undefined }
    let live = true
    whenPageShown().then(() => { if (live) load() })
    return () => { live = false }
  }, [load, afterFirstView])
  return [routes, load]
}
