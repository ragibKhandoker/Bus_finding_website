import { describe, expect, it } from 'vitest'
import { pageNumbers } from './Pager'

describe('page numbers', () => {
  it('lists every page when there are only a few', () => {
    expect(pageNumbers(1, 4)).toEqual([1, 2, 3, 4])
    expect(pageNumbers(3, 7)).toEqual([1, 2, 3, 4, 5, 6, 7])
  })
  it('keeps the first, last and nearby pages of a long list, with gaps between', () => {
    expect(pageNumbers(6, 17)).toEqual([1, 'gap-5', 5, 6, 7, 'gap-17', 17])
    expect(pageNumbers(1, 17)).toEqual([1, 2, 'gap-17', 17])
    expect(pageNumbers(17, 17)).toEqual([1, 'gap-16', 16, 17])
  })
  it('shows a single skipped page as its number instead of a gap', () => {
    expect(pageNumbers(4, 17)).toEqual([1, 2, 3, 4, 5, 'gap-17', 17])
  })
})
