import React, { useEffect, useRef } from 'react'
import L from 'leaflet'
import 'leaflet/dist/leaflet.css'
import { t } from '../../models/i18n'
import { DHAKA_CENTER, LEVEL_LABEL, LEVEL_RADIUS, levelColor } from '../../models/demand'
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

const pin = (className, label) => L.divIcon({ className: '', html: `<div class="dm-pin ${className}" aria-hidden="true">${label}</div>`, iconSize: [30, 30], iconAnchor: [15, 15] })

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
      if (GLOW_METERS[p.level]) L.circle([p.lat, p.lng], { radius: GLOW_METERS[p.level], stroke: false, fillColor: color, fillOpacity: 0.16, interactive: false }).addTo(heat.current)
      const isSelected = p.id === selected
      const circle = L.circleMarker([p.lat, p.lng], {
        radius: (LEVEL_RADIUS[p.level] || 4) + (isSelected ? 3 : 0), color: isSelected ? '#0b1f17' : 'rgba(10,25,18,.75)', weight: isSelected ? 3 : 1.5,
        fillColor: color, fillOpacity: p.level === 'none' ? 0.55 : 0.88,
      })
      circle.bindTooltip(`<b>${t(p.name)}</b><br>${t(LEVEL_LABEL[p.level])}${p.score ? ` · ${p.score}` : ''}`, { direction: 'top', offset: [0, -6] })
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
    if (place) placeMarker.current = L.marker([place.lat, place.lng], { icon: pin('is-place', '●'), keyboard: false, zIndexOffset: 800 }).bindTooltip(t(place.name)).addTo(map)
  }, [place])

  useEffect(() => {
    if (mapRef.current && focus) mapRef.current.setView([focus.lat, focus.lng], focus.zoom || 15, { animate: true })
  }, [focus?.key]) // eslint-disable-line react-hooks/exhaustive-deps

  return <div className="dm-map" ref={box} role="application" aria-label={t('Bus demand map of Dhaka')} />
}
