import { expect, it } from 'vitest'
import { toPageParams } from './paging'

it('maps table state to page, pageSize (max 100) and sort (UI-002)', () => {
  expect(toPageParams({ pageIndex: 0, pageSize: 25 })).toEqual({ page: 1, pageSize: 25 })
  expect(toPageParams({ pageIndex: 2, pageSize: 500 }, [{ id: 'createdAt', desc: true }])).toEqual({ page: 3, pageSize: 100, sort: '-createdAt' })
  expect(toPageParams({ pageIndex: 0, pageSize: 10 }, [{ id: 'name', desc: false }]).sort).toBe('name')
})
