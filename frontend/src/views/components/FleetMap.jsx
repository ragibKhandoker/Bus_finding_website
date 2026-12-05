import React, { useEffect, useRef } from 'react'
import L from 'leaflet'
import 'leaflet/dist/leaflet.css'
import { t } from '../../models/i18n'
import { statusOf } from '../../models/fleet'
import { cooperativeTouchHint, fitPadding, isTouchScreen, watchLeafletResize } from './mapResponsive'

// Live fleet tracking: every bus of the owner on one map (Leaflet + OpenStreetMap, like the project's other maps, so no
// API key is needed).
//   buses     [{ id, lat, lng, heading, status, label }]  only buses with a position
//   selected  the selected bus id: drawn larger, with its route and path
//   stops     the selected bus's route in travel order [{ name, lat, lng }]
//   trail     the selected bus's path on this trip [{ lat, lng }]
//   onPick    called with a bus id when its marker is clicked
//   recenter  change this number to centre on the selected bus
// The map is made once; markers glide to new positions instead of being redrawn, so pushed updates look like movement.
const TILES = 'https://tile.openstreetmap.org/{z}/{x}/{y}.png'
const ATTRIBUTION = '&copy; <a href="https://www.openstreetmap.org/copyright" target="_blank" rel="noreferrer">OpenStreetMap</a> contributors'
const DHAKA = [23.7808, 90.4093]
const BUS_SVG = '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2.3" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M8 6v6"/><path d="M15 6v6"/><path d="M2 12h19.6"/><path d="M18 18h3s.5-1.7.8-2.8c.1-.4.2-.8.2-1.2 0-.4-.1-.8-.2-1.2l-1.4-5C20.1 6.8 19.1 6 18 6H4a2 2 0 0 0-2 2v10h3"/><circle cx="7" cy="18" r="2"/><path d="M9 18h5"/><circle cx="16" cy="18" r="2"/></svg>'
const ok = (p) => p && Number.isFinite(p.lat) && Number.isFinite(p.lng)

const busIcon = (bus, selected) => {
  const tone = statusOf(bus.status).tone
  const size = selected ? 42 : 34
  const heading = bus.heading != null && bus.status === 'RUNNING' ? `<i class="fleet-heading" style="transform:rotate(${bus.heading}deg)"></i>` : ''
  return L.divIcon({
    className: '',
    html: `<div class="fleet-marker is-${tone}${selected ? ' is-selected' : ''}">${heading}<span>${BUS_SVG}</span></div>`,
    iconSize: [size, size], iconAnchor: [size / 2, size / 2],
  })
}
const endPin = (label, className) => L.divIcon({ className: '', html: `<div class="gmap-pin ${className}">${label}</div>`, iconSize: [28, 28], iconAnchor: [14, 14] })

export default function FleetMap({ buses = [], selected = null, stops = [], trail = [], onPick, recenter = 0 }) {
  const box = useRef(null)
  const mapRef = useRef(null)
  const markers = useRef(new Map())
  const routeLayer = useRef(null)
  const trailLine = useRef(null)
  const fittedFleet = useRef(false)
  const fittedRoute = useRef('')
  const pickRef = useRef(onPick)
  pickRef.current = onPick

  useEffect(() => {
    const touch = isTouchScreen()
    const map = L.map(box.current, { center: DHAKA, zoom: 12, scrollWheelZoom: true, dragging: !touch, tap: !touch, zoomControl: true })
    L.tileLayer(TILES, { maxZoom: 19, attribution: ATTRIBUTION }).addTo(map)
    routeLayer.current = L.layerGroup().addTo(map)
    mapRef.current = map
    const resize = setTimeout(() => map.invalidateSize(), 200)
    const stopWatching = watchLeafletResize(box.current, map)
    const stopHint = touch ? cooperativeTouchHint(box.current) : () => {}
    const all = markers.current
    return () => {
      clearTimeout(resize); stopWatching(); stopHint()
      all.forEach((m) => cancelAnimationFrame(m.anim))
      all.clear()
      map.remove(); mapRef.current = null
    }
  }, [])

  // The buses: add new markers, glide moved ones, drop ones that no longer have a position.
  useEffect(() => {
    const map = mapRef.current
    if (!map) return
    const seen = new Set()
    buses.filter(ok).forEach((bus) => {
      seen.add(bus.id)
      const isSelected = bus.id === selected
      const target = L.latLng(bus.lat, bus.lng)
      let entry = markers.current.get(bus.id)
      if (!entry) {
        const marker = L.marker(target, { icon: busIcon(bus, isSelected), keyboard: true, title: bus.label, zIndexOffset: isSelected ? 1000 : 0 })
          .bindTooltip(bus.label).on('click', () => pickRef.current?.(bus.id)).addTo(map)
        entry = { marker, anim: 0, key: '' }
        markers.current.set(bus.id, entry)
      } else {
        const from = entry.marker.getLatLng()
        if (from.lat !== target.lat || from.lng !== target.lng) {
          const startAt = performance.now()
          cancelAnimationFrame(entry.anim)
          const step = (time) => {
            const k = Math.min(1, (time - startAt) / 900)
            const e = 1 - (1 - k) ** 3
            entry.marker.setLatLng([from.lat + (target.lat - from.lat) * e, from.lng + (target.lng - from.lng) * e])
            if (k < 1) entry.anim = requestAnimationFrame(step)
          }
          entry.anim = requestAnimationFrame(step)
        }
      }
      const key = `${bus.status}|${isSelected}|${bus.status === 'RUNNING' ? Math.round(bus.heading ?? -1) : ''}`
      if (entry.key !== key) {
        entry.key = key
        entry.marker.setIcon(busIcon(bus, isSelected))
        entry.marker.setZIndexOffset(isSelected ? 1000 : 0)
        entry.marker.setTooltipContent(bus.label)
      }
    })
    markers.current.forEach((entry, id) => {
      if (!seen.has(id)) { cancelAnimationFrame(entry.anim); entry.marker.remove(); markers.current.delete(id) }
    })
    // The first time buses are on the map, show them all.
    const points = buses.filter(ok).map((b) => [b.lat, b.lng])
    if (!fittedFleet.current && points.length && !selected) {
      fittedFleet.current = true
      if (points.length === 1) map.setView(points[0], 14)
      else map.fitBounds(L.latLngBounds(points), { padding: [fitPadding(box.current), fitPadding(box.current)], maxZoom: 15 })
    }
  }, [buses, selected])

  // The selected bus's route: line through the stops, dots for stops, A and B at the ends. Fitted once per route.
  useEffect(() => {
    const map = mapRef.current
    const layer = routeLayer.current
    if (!map || !layer) return
    layer.clearLayers()
    const points = stops.filter(ok).map((s) => [s.lat, s.lng])
    if (points.length < 2) { fittedRoute.current = ''; return }
    L.polyline(points, { color: '#19865e', weight: 5, opacity: 0.55 }).addTo(layer)
    stops.filter(ok).forEach((s, i, all) => {
      if (i === 0) L.marker([s.lat, s.lng], { icon: endPin('A', 'gmap-start'), keyboard: false }).bindTooltip(t(s.name)).addTo(layer)
      else if (i === all.length - 1) L.marker([s.lat, s.lng], { icon: endPin('B', 'gmap-end'), keyboard: false }).bindTooltip(t(s.name)).addTo(layer)
      else L.circleMarker([s.lat, s.lng], { radius: 4, color: '#ffffff', weight: 2, fillColor: '#19865e', fillOpacity: 1 }).bindTooltip(t(s.name)).addTo(layer)
    })
    const key = `${selected}|${points.length}|${points[0].join(',')}`
    if (fittedRoute.current !== key) {
      fittedRoute.current = key
      const bounds = L.latLngBounds(points)
      const bus = buses.find((b) => b.id === selected)
      if (ok(bus)) bounds.extend([bus.lat, bus.lng])
      map.fitBounds(bounds, { padding: [fitPadding(box.current), fitPadding(box.current)] })
    }
  }, [stops, selected]) // eslint-disable-line react-hooks/exhaustive-deps

  // Where the selected bus has been on this trip.
  useEffect(() => {
    const map = mapRef.current
    if (!map) return
    const points = trail.filter(ok).map((p) => [p.lat, p.lng])
    if (points.length < 2) { trailLine.current?.remove(); trailLine.current = null; return }
    if (!trailLine.current) trailLine.current = L.polyline(points, { color: '#2563eb', weight: 4, opacity: 0.8, dashArray: '2 8', lineCap: 'round' }).addTo(map)
    else trailLine.current.setLatLngs(points)
  }, [trail])

  useEffect(() => {
    const bus = buses.find((b) => b.id === selected)
    if (recenter && mapRef.current && ok(bus)) mapRef.current.setView([bus.lat, bus.lng], Math.max(mapRef.current.getZoom(), 15), { animate: true })
  }, [recenter]) // eslint-disable-line react-hooks/exhaustive-deps

  return <div ref={box} className="fleet-map" role="region" aria-label={t('Fleet map')} />
}
