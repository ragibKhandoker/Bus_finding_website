import React, { useEffect, useRef } from 'react'
import L from 'leaflet'
import 'leaflet/dist/leaflet.css'
import { t } from '../../models/i18n'
import { DHAKA_CENTER, LEVEL_LABEL, LEVEL_RADIUS, MARKS, levelColor } from '../../models/demand'
import { cooperativeTouchHint, isTouchScreen, watchLeafletResize } from './mapResponsive'

// The demand heatmap on the project's OpenStreetMap/Leaflet map (no API key needed). Each checkpoint is a circle
// coloured and sized by its demand level, with a soft glow around busy ones, so busy areas stand out like a heatmap.
//   points    [{ id, name, lat, lng, score, level }]   checkpoints in view, from the server
//   selected  the id of the open checkpoint
//   me        the user's GPS position, or null (never made up)
//   place     the searched place { name, lat, lng }, or null
//   focus     { lat, lng, zoom, key }: move the map there when key changes
//   onView    called with the visible area { south, west, north, east } after the map moves
const TILES = 'https://tile.openstreetmap.org/{z}/{x}/{y}.png'
const ATTRIBUTION = '&copy; <a href="https://www.openstreetmap.org/copyright" target="_blank" rel="noreferrer">OpenStreetMap</a> contributors'
// Greater Dhaka, with a margin: the map does not wander off to other cities.
const DHAKA_BOUNDS = [[23.55, 90.15], [24.0, 90.65]]
const GLOW_METERS = { 'very-high': 420, high: 330, medium: 240 }

// The searched place: a teardrop pin whose tip touches the spot.
const PLACE_PIN_SVG = `<svg width="28" height="38" viewBox="0 0 28 38" aria-hidden="true"><path d="M14 1C7 1 1.5 6.4 1.5 13.3 1.5 22.6 14 37 14 37s12.5-14.4 12.5-23.7C26.5 6.4 21 1 14 1z" fill="${MARKS.place}" stroke="#fff" stroke-width="2"/><circle cx="14" cy="13.5" r="4.6" fill="#fff"/></svg>`
const placePin = L.divIcon({ className: 'dm-place-pin', html: PLACE_PIN_SVG, iconSize: [28, 38], iconAnchor: [14, 37] })

const pin = (className, label) =>L.divIcon({ className: '', html: `<div class="dm-pin ${className}" aria-hidden="true">${label}</div>`, iconSize: [30, 30], iconAnchor: [15, 15] })

export default function DemandMap({ points = [], selected, onSelect, me, place, focus, onView }) {
  const box = useRef(null)
  const mapRef = useRef(null)
  const heat = useRef(null)
  const marks = useRef(null)
  const meMarker = useRef(null)
  const placeMarker = useRef(null)
  const viewRef = useRef(onView)
  viewRef.current = onView
  const selectRef = useRef(onSelect)
  selectRef.current = onSelect

  useEffect(() => {
    const touch = isTouchScreen()
    const map = L.map(box.current, {
      center: [DHAKA_CENTER.lat, DHAKA_CENTER.lng], zoom: 12, minZoom: 11, maxZoom: 18, maxBounds: DHAKA_BOUNDS, maxBoundsViscosity: 0.8,
      scrollWheelZoom: true, dragging: !touch, tap: !touch, zoomControl: true,
    })
    L.tileLayer(TILES, { maxZoom: 19, attribution: ATTRIBUTION }).addTo(map)
    heat.current = L.layerGroup().addTo(map)
    marks.current = L.layerGroup().addTo(map)
    mapRef.current = map
    let timer = 0
    const report = () => {
      window.clearTimeout(timer)
      timer = window.setTimeout(() => {
        const b = map.getBounds()
        viewRef.current?.({ south: +b.getSouth().toFixed(5), west: +b.getWest().toFixed(5), north: +b.getNorth().toFixed(5), east: +b.getEast().toFixed(5) })
      }, 350)
    }
    map.on('moveend', report)
    const resize = setTimeout(() => { map.invalidateSize(); report() }, 200)
    const stopWatching = watchLeafletResize(box.current, map)
    const stopHint = touch ? cooperativeTouchHint(box.current) : () => {}
    return () => { clearTimeout(resize); window.clearTimeout(timer); stopWatching(); stopHint(); map.remove(); mapRef.current = null }
  }, [])

  // Checkpoints: the glow under, the circle on top. Bigger and warmer means more demand.
  useEffect(() => {
    if (!heat.current || !marks.current) return
    heat.current.clearLayers(); marks.current.clearLayers()
    const ordered = [...points].sort((a, b) => a.score - b.score) // busiest drawn last, on top
    ordered.forEach((p) => {
      const color = levelColor(p.level)
      const quiet = p.level === 'none' || !LEVEL_RADIUS[p.level]
      if (GLOW_METERS[p.level]) L.circle([p.lat, p.lng], { radius: GLOW_METERS[p.level], stroke: false, fillColor: color, fillOpacity: 0.16, interactive: false }).addTo(heat.current)
      const isSelected = p.id === selected
      const radius = (quiet ? 3.5 : LEVEL_RADIUS[p.level]) + (isSelected ? 4 : 0)
      // The tapped stop: a white halo under a black ring, and its name stays on screen.
      if (isSelected) L.circleMarker([p.lat, p.lng], { radius: radius + 4, color: '#fff', weight: 5, fill: false, interactive: false }).addTo(marks.current)
      // Stops with no bookings are small hollow dots, so they read as plain bus stops, not as demand.
      const circle = L.circleMarker([p.lat, p.lng], isSelected
        ? { radius, color: MARKS.selected, weight: 3, fillColor: quiet ? MARKS.quietFill : color, fillOpacity: 1 }
        : quiet ? { radius, color: MARKS.quietStroke, weight: 1.5, fillColor: MARKS.quietFill, fillOpacity: 1 }
          : { radius, color: 'rgba(10,25,18,.75)', weight: 1.5, fillColor: color, fillOpacity: 0.9 })
      // In words: the stop, how busy it is, how many people that is, and what a tap does.
      const count = p.score ? `<br>${t('{n} bookings and boardings', { n: p.score })}` : ''
      if (isSelected) circle.bindTooltip(`<b>${t(p.name)}</b>`, { permanent: true, direction: 'top', offset: [0, -radius - 4], className: 'dm-selected-label' })
      else circle.bindTooltip(`<b>${t(p.name)}</b><br>${t(quiet ? 'Bus stop · no bookings yet' : LEVEL_LABEL[p.level])}${count}<br><small>${t('Tap for details')}</small>`, { direction: 'top', offset: [0, -6] })
      circle.on('click', () => selectRef.current?.(p.id))
      circle.addTo(marks.current)
    })
  }, [points, selected])

  // The user's position: a blue dot (only a real GPS fix).
  useEffect(() => {
    const map = mapRef.current
    if (!map) return
    if (meMarker.current) { meMarker.current.remove(); meMarker.current = null }
    if (me) meMarker.current = L.marker([me.lat, me.lng], { icon: pin('is-me', ''), keyboard: false, zIndexOffset: 900 }).bindTooltip(t('You are here')).addTo(map)
  }, [me])

  // The searched place: a pin.
  useEffect(() => {
    const map = mapRef.current
    if (!map) return
    if (placeMarker.current) { placeMarker.current.remove(); placeMarker.current = null }
    // A purple map pin, shaped unlike any circle on the map, with the place's name on it.
    if (place) placeMarker.current = L.marker([place.lat, place.lng], { icon: placePin, keyboard: false, zIndexOffset: 800 })
      .bindTooltip(`<b>${t(place.name)}</b><br><small>${t('The place you searched')}</small>`, { direction: 'top', offset: [0, -34] }).addTo(map)
  }, [place])

  useEffect(() => {
    if (mapRef.current && focus) mapRef.current.setView([focus.lat, focus.lng], focus.zoom || 15, { animate: true })
  }, [focus?.key]) // eslint-disable-line react-hooks/exhaustive-deps

  return <div className="dm-map" ref={box} role="application" aria-label={t('Bus demand map of Dhaka')} />
}
