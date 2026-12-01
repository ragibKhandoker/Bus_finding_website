import { useEffect, useState } from 'react'
import { apiRequest as request } from '../models/api'
import { errorText } from '../models/messages'

// The fare a ride between two stops of a route will cost, asked from the server (GET /trip/fare-estimate) so it
// uses the route's admin-set rates and the exact rule ending the trip charges. Asks again when a stop changes;
// an answer for stops the rider has since changed is ignored.
// Returns { status: 'idle' | 'loading' | 'ready' | 'error', estimate, message }.
export function useFareEstimate(routeId, from, to) {
  const [state, setState] = useState({ status: 'idle', estimate: null, message: '' })
  useEffect(() => {
    if (!routeId || !from || !to || from === to) { setState({ status: 'idle', estimate: null, message: '' }); return undefined }
    let current = true
    setState((old) => ({ status: 'loading', estimate: old.estimate, message: '' }))
    const query = new URLSearchParams({ busId: routeId, from, to })
    request(`/trip/fare-estimate?${query}`)
      .then((data) => { if (current) setState({ status: 'ready', estimate: data.data, message: '' }) })
      .catch((e) => { if (current) setState({ status: 'error', estimate: null, message: errorText(e) }) })
    return () => { current = false }
  }, [routeId, from, to])
  return state
}
