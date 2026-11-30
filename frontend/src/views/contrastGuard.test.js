import { describe, expect, it } from 'vitest'
import { contrast, needsEdge, needsLift, over, parseColor } from './contrastGuard'

// A fake element with a size, a computed style and a parent.
const box = (style, parent = null, size = { width: 200, height: 80 }) => ({
  style: { display: 'block', visibility: 'visible', backgroundImage: 'none', borderTopLeftRadius: '0px', ...style },
  parentElement: parent,
  classList: { contains: () => false },
  getBoundingClientRect: () => size,
})
const styles = (el) => el?.style || { backgroundColor: 'rgb(19, 43, 34)' } // the page (documentElement)

describe('contrast guard', () => {
  it('reads the colours browsers report', () => {
    expect(parseColor('rgb(1, 2, 3)')).toEqual([1, 2, 3, 1])
    expect(parseColor('rgba(1, 2, 3, 0.5)')).toEqual([1, 2, 3, 0.5])
    expect(parseColor('transparent')).toEqual([0, 0, 0, 0])
    expect(parseColor('color(srgb 1 0 0 / 0.5)')).toEqual([255, 0, 0, 0.5])
  })

  it('layers a see-through colour over the one behind', () => {
    expect(over([255, 255, 255, 0.5], [0, 0, 0, 1])).toEqual([127.5, 127.5, 127.5, 1])
    expect(contrast([255, 255, 255], [0, 0, 0])).toBeCloseTo(21)
  })

  it('flags a box that is nearly the colour of the card behind it', () => {
    const card = box({ backgroundColor: 'rgb(29, 43, 38)' })
    const facts = box({ backgroundColor: 'rgb(36, 53, 47)', borderTopLeftRadius: '14px' }, card)
    expect(needsLift(facts, styles)).toBe(true)
  })

  it('leaves alone a box that already stands out, a tiny one, and a see-through one', () => {
    const card = box({ backgroundColor: 'rgb(29, 43, 38)' })
    expect(needsLift(box({ backgroundColor: 'rgb(230, 245, 237)' }, card), styles)).toBe(false)
    expect(needsLift(box({ backgroundColor: 'rgb(36, 53, 47)' }, card, { width: 12, height: 12 }), styles)).toBe(false)
    expect(needsLift(box({ backgroundColor: 'rgba(36, 53, 47, 0.1)' }, card), styles)).toBe(false)
  })

  it('treats a same-colour square wrapper as seamless, but a same-colour rounded card as hidden', () => {
    const card = box({ backgroundColor: 'rgb(29, 43, 38)' })
    expect(needsLift(box({ backgroundColor: 'rgb(29, 43, 38)' }, card), styles)).toBe(false)
    expect(needsLift(box({ backgroundColor: 'rgb(29, 43, 38)', borderTopLeftRadius: '12px' }, card), styles)).toBe(true)
  })

  it('gives every component without a border of its own an edge', () => {
    const page = box({ backgroundColor: 'rgb(255, 255, 255)' })
    const bordered = { borderTopWidth: '1px', borderRightWidth: '1px', borderBottomWidth: '1px', borderLeftWidth: '1px',
      borderTopStyle: 'solid', borderRightStyle: 'solid', borderBottomStyle: 'solid', borderLeftStyle: 'solid',
      borderTopColor: 'rgb(0, 0, 0)', borderRightColor: 'rgb(0, 0, 0)', borderBottomColor: 'rgb(0, 0, 0)', borderLeftColor: 'rgb(0, 0, 0)' }
    expect(needsEdge(box({ backgroundColor: 'rgb(25, 134, 94)' }, page), styles)).toBe(true) // a filled button
    expect(needsEdge(box({ backgroundColor: 'rgb(232, 244, 235)' }, page, { width: 60, height: 22 }), styles)).toBe(true) // a chip
    expect(needsEdge(box({ backgroundColor: 'rgba(0, 0, 0, 0)', backgroundImage: 'linear-gradient(red, blue)' }, page), styles)).toBe(true)
    expect(needsEdge(box({ backgroundColor: 'rgb(255, 255, 255)', ...bordered }, page), styles)).toBe(false) // has its own
    expect(needsEdge(box({ backgroundColor: 'rgba(0, 0, 0, 0)' }, page), styles)).toBe(false) // no surface
    expect(needsEdge(box({ backgroundColor: 'rgb(25, 134, 94)' }, page, { width: 10, height: 10 }), styles)).toBe(false) // a dot
    expect(needsEdge(box({ backgroundColor: 'rgb(25, 134, 94)', backgroundImage: 'url(bus.jpg)' }, page), styles)).toBe(false) // a photo
  })
})
