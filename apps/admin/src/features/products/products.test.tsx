import { cleanup, fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http } from 'msw'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { resetSession } from '@/api/session'
import { problem } from '@/test/handlers'
import { categoryId } from '@/test/masters-fixtures'
import { setViewport } from '@/test/matchMedia'
import { productId } from '@/test/products-fixtures'
import { allGrants, serveProducts } from '@/test/products-server'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'

async function choose(combobox: string, option: string | RegExp) {
  await waitFor(() => expect(screen.getByRole('combobox', { name: combobox })).toBeEnabled())
  await userEvent.click(screen.getByRole('combobox', { name: combobox }))
  await userEvent.click(await screen.findByRole('option', { name: option }))
}

/** Sets a field at once; the long compliance fields would take long to type. */
const setField = (label: string, value: string) => fireEvent.change(screen.getByLabelText(label), { target: { value } })

const FOOD_VALUES: [string, string][] = [
  ['Ingredients', 'Coriander, cumin, turmeric'],
  ['Nutrition per 100 g or 100 ml', 'Energy 310 kcal'],
  ['Allergens', 'None'],
  ['Storage and usage instructions', 'Keep dry'],
  ['Manufacturer or packer name and address', 'Sunrise Foods, Ahmedabad'],
  ['Generic name', 'Spice blend'],
  ['Net quantity', '300 g'],
  ['Consumer care contact', 'care@example.test'],
]

async function fillBasics({ food = true }: { food?: boolean } = {}) {
  await userEvent.type(await screen.findByLabelText('Name'), 'Masala Mix 300 g')
  await userEvent.type(screen.getByLabelText('SKU'), 'MM-300')
  await choose('Category', food ? 'Food > Spice mixes' : 'Household (global)')
  await choose('Unit', 'pcs (Pieces)')
  await userEvent.type(screen.getByLabelText('MRP'), '100')
  await userEvent.type(screen.getByLabelText('Selling price'), '95')
  await userEvent.type(screen.getByLabelText('HSN code'), '2106')
}

async function fillFood() {
  await choose('Vegetarian or non-vegetarian', 'Vegetarian')
  for (const [label, value] of FOOD_VALUES) setField(label, value)
}

const create = () => userEvent.click(screen.getByRole('button', { name: 'Create product' }))
const png = (name = 'tin.png') => new File(['x'], name, { type: 'image/png' })

beforeEach(() => {
  resetSession()
  setViewport(1280)
  URL.createObjectURL = vi.fn(() => 'blob:product-image')
  URL.revokeObjectURL = vi.fn()
})

afterEach(() => vi.restoreAllMocks())

describe('UI-T-045: ProductList', () => {
  it('UI-T-045: shows the main image, badges for a hidden and an inactive product, and sends search, category, status and sort', async () => {
    const api = serveProducts()
    renderApp('/products')
    const table = await screen.findByRole('table', { name: 'Products' })
    const rows = within(table).getAllByRole('row')
    expect(rows).toHaveLength(4) // header and three products
    const masala = within(table).getByRole('link', { name: 'Masala Mix 200 g' }).closest('tr') as HTMLElement
    await waitFor(() => expect(masala.querySelector('img')).toHaveAttribute('src', 'blob:product-image'))
    expect(masala).toHaveTextContent('MM-200')
    expect(masala).toHaveTextContent('Food > Spice mixes'.split(' > ')[1] ?? '')
    expect(masala).toHaveTextContent('₹100.00')
    expect(masala).toHaveTextContent('₹95.00')
    expect(masala).toHaveTextContent('120 pcs')
    const hamper = within(table).getByRole('link', { name: /^Festive hamper/ }).closest('tr') as HTMLElement
    expect(hamper).toHaveTextContent('Hidden on website')
    expect(hamper).not.toHaveTextContent('Inactive')
    expect(within(table).getByRole('link', { name: 'Floor cleaner 1 l' }).closest('tr')).toHaveTextContent('Inactive')
    // The list asks for the columns it shows, with the image thumbnail.
    const first = api.calls.find((entry) => entry.call === 'GET /v1/products')
    expect(first?.query.get('fields')).toContain('mainImageFileId')
    expect(api.calls.some((entry) => entry.call.startsWith('GET /v1/files/') && entry.query.get('size') === 'thumb')).toBe(true)

    await userEvent.type(screen.getByLabelText('Search'), 'MM-2')
    await waitFor(() => expect(within(screen.getByRole('table', { name: 'Products' })).getAllByRole('row')).toHaveLength(2))
    expect(api.calls.at(-1)?.query.get('q')).toBe('MM-2')
    await userEvent.clear(screen.getByLabelText('Search'))
    await choose('Status', 'Inactive')
    await waitFor(() => expect(screen.getByRole('table', { name: 'Products' })).toHaveTextContent('Floor cleaner 1 l'))
    expect(api.calls.at(-1)?.query.get('active')).toBe('false')
    await choose('Sort by', 'Last changed')
    await waitFor(() => expect(api.calls.at(-1)?.query.get('sort')).toBe('-updatedAt'))
    await choose('Category', 'Household (global)')
    await waitFor(() => expect(api.calls.at(-1)?.query.get('categoryId')).toBe(categoryId(2)))
  })

  it('UI-T-045: revokes the object URLs of the images when the page is left (SEC-UI-009)', async () => {
    serveProducts()
    renderApp('/products')
    const table = await screen.findByRole('table', { name: 'Products' })
    await waitFor(() => expect(table.querySelectorAll('img').length).toBeGreaterThan(0))
    cleanup()
    expect(URL.revokeObjectURL).toHaveBeenCalledWith('blob:product-image')
  })

  it('UI-T-045: an empty list offers New and Import; a user who may only view sees neither, nor Edit', async () => {
    serveProducts({ start: [] })
    renderApp('/products')
    expect(await screen.findByText('No products yet.')).toBeInTheDocument()
    expect(screen.getAllByRole('link', { name: 'New product' }).length).toBeGreaterThan(0)
    expect(screen.getAllByRole('link', { name: 'Import' }).length).toBeGreaterThan(0)
    cleanup()
    resetSession()
    serveProducts({ roleKind: 'staff', grants: allGrants(['view']) })
    renderApp('/products')
    await screen.findByRole('table', { name: 'Products' })
    expect(screen.queryByRole('link', { name: 'New product' })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Import' })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: /^Edit / })).not.toBeInTheDocument()
  })

  it('UI-T-045: without view access to Categories the list stays usable and the category filter is hidden', async () => {
    serveProducts()
    server.use(http.get('*/v1/categories', () => problem(403, 'forbidden', 'Forbidden')))
    renderApp('/products')
    expect(await screen.findByRole('table', { name: 'Products' })).toBeInTheDocument()
    expect(screen.getByRole('combobox', { name: 'Status' })).toBeInTheDocument()
    expect(screen.queryByRole('combobox', { name: 'Category' })).not.toBeInTheDocument()
  })

  it('UI-T-045: a failed load shows the error with Retry', async () => {
    serveProducts()
    server.use(http.get('*/v1/products', () => problem(500, 'server-error', 'Boom'), { once: true }))
    renderApp('/products')
    await userEvent.click(await screen.findByRole('button', { name: 'Retry' }))
    expect(await screen.findByRole('table', { name: 'Products' })).toBeInTheDocument()
  })
})

describe('UI-T-046: ProductForm prices and HSN', () => {
  it('UI-T-046: MRP 100 with selling price 105 is refused on blur and nothing is sent; HSN 123 is refused', async () => {
    const api = serveProducts()
    renderApp('/products/new')
    await fillBasics()
    await userEvent.clear(screen.getByLabelText('Selling price'))
    await userEvent.type(screen.getByLabelText('Selling price'), '105')
    await userEvent.tab()
    expect(await screen.findByText('Selling price cannot be above MRP.')).toBeInTheDocument()
    expect(screen.getByLabelText('Selling price')).toHaveAttribute('aria-invalid', 'true')
    await userEvent.clear(screen.getByLabelText('HSN code'))
    await userEvent.type(screen.getByLabelText('HSN code'), '123')
    await userEvent.tab()
    expect(await screen.findByText('The HSN code must have 4 to 8 digits.')).toBeInTheDocument()
    await create()
    expect(api.writes()).toHaveLength(0)
    expect(screen.getByLabelText('Selling price')).toHaveFocus()
  })

  it('UI-T-046: the server refusing the price shows the message on the selling price', async () => {
    serveProducts()
    server.use(http.post('*/v1/products', () => problem(422, 'price-above-mrp', 'The selling price is above the MRP.'), { once: true }))
    renderApp('/products/new')
    await fillBasics({ food: false })
    await create()
    expect(await screen.findByText('Selling price cannot be above MRP.')).toBeInTheDocument()
    await waitFor(() => expect(screen.getByLabelText('Selling price')).toHaveFocus())
  })

  it('UI-T-046: a taken SKU is shown on the SKU; a saved Food product returns to the list with one key and the compliance values', async () => {
    const api = serveProducts()
    const { router } = renderApp('/products/new')
    await fillBasics()
    await fillFood()
    await userEvent.clear(screen.getByLabelText('SKU'))
    await userEvent.type(screen.getByLabelText('SKU'), 'mm-200')
    await create()
    expect(await screen.findByText('Another product already has this SKU.')).toBeInTheDocument()
    await userEvent.clear(screen.getByLabelText('SKU'))
    await userEvent.type(screen.getByLabelText('SKU'), 'MM-300')
    await create()
    await waitFor(() => expect(router.state.location.pathname).toBe('/products'))
    const sent = api.writes().filter((entry) => entry.call === 'POST /v1/products')
    expect(sent).toHaveLength(2)
    expect(sent[1]?.body).toMatchObject({
      name: 'Masala Mix 300 g',
      sku: 'MM-300',
      categoryId: categoryId(3),
      globalCategoryId: null,
      mrp: 100,
      sellingPrice: 95,
      hsnCode: '2106',
      taxType: 'taxable',
      taxOnDefault: true,
      rates: null,
      compliance: { vegStatus: 'Vegetarian', ingredients: 'Coriander, cumin, turmeric', netQuantity: '300 g' },
    })
    expect(sent[1]?.key).toBeTruthy()
    expect(sent[1]?.key).not.toBe(sent[0]?.key)
  })
})

describe('UI-T-074: ProductForm tax', () => {
  it('UI-T-074: the company default is shown read-only; "Use company default" off needs an own rate, sent as 9 / 9 / 18 with taxOnDefault false', async () => {
    const api = serveProducts()
    renderApp('/products/new')
    await fillBasics({ food: false })
    const useDefault = await screen.findByRole('switch', { name: 'Use company default' })
    expect(useDefault).toBeChecked()
    expect(screen.getByLabelText('CGST (%)')).toHaveValue('6')
    expect(screen.getByLabelText('SGST (%)')).toHaveValue('6')
    expect(screen.getByLabelText('IGST (%)')).toHaveValue('12')
    expect(screen.getByLabelText('IGST (%)')).toHaveAttribute('readonly')
    await userEvent.click(useDefault)
    await create()
    expect(await screen.findByText('Choose a tax rate.')).toBeInTheDocument()
    expect(api.writes()).toHaveLength(0)
    await choose('Tax rate', 'GST 18%')
    expect(screen.getByLabelText('CGST (%)')).toHaveValue('9')
    expect(screen.getByLabelText('IGST (%)')).toHaveValue('18')
    await create()
    await waitFor(() => expect(api.writes()).toHaveLength(1))
    expect(api.writes()[0]?.body).toMatchObject({ taxOnDefault: false, rates: { cgstRate: 9, sgstRate: 9, igstRate: 18 } })
  })

  it('UI-T-074: without a company default the notice shows and the product needs its own rate', async () => {
    const api = serveProducts({ configured: false })
    renderApp('/products/new')
    await fillBasics({ food: false })
    expect(await screen.findByText('Tax defaults not set.')).toBeInTheDocument()
    expect(screen.getByRole('switch', { name: 'Use company default' })).toBeDisabled()
    expect(screen.getByRole('switch', { name: 'Use company default' })).not.toBeChecked()
    await create()
    expect(await screen.findByText('Choose a tax rate.')).toBeInTheDocument()
    expect(api.writes()).toHaveLength(0)
  })

  it('UI-T-074: a tax type without tax hides the rate fields and sends no rates', async () => {
    const api = serveProducts()
    renderApp('/products/new')
    await fillBasics({ food: false })
    await choose('Tax type', 'Exempt')
    expect(screen.queryByLabelText('CGST (%)')).not.toBeInTheDocument()
    expect(screen.queryByRole('switch', { name: 'Use company default' })).not.toBeInTheDocument()
    await create()
    await waitFor(() => expect(api.writes()).toHaveLength(1))
    expect(api.writes()[0]?.body).toMatchObject({ taxType: 'exempt', taxOnDefault: false, rates: null })
  })

  it('UI-T-074: a staff user sees the same default from getProductDefaults, without reading the company default or the tax master', async () => {
    const api = serveProducts({ roleKind: 'staff', grants: allGrants(['view', 'create']).filter((grant) => grant.module !== 'tax') })
    renderApp('/products/new')
    await waitFor(() => expect(screen.getByLabelText('IGST (%)')).toHaveValue('12'))
    expect(screen.getByRole('switch', { name: 'Use company default' })).toBeChecked()
    expect(api.masters.calls.some((entry) => entry.call.includes('tax-defaults') || entry.call.includes('tax/rates'))).toBe(false)
    expect(api.calls.some((entry) => entry.call === 'GET /v1/products/defaults')).toBe(true)
  })
})

describe('UI-T-075: ProductForm compliance', () => {
  it('UI-T-075: Food shows the FSSAI and Legal Metrology fields as required, Packaged only Legal Metrology, Other none', async () => {
    serveProducts()
    renderApp('/products/new')
    await screen.findByLabelText('Name')
    expect(screen.getByText('Choose a category to see the compliance fields it needs.')).toBeInTheDocument()
    await choose('Category', 'Food > Spice mixes')
    expect(screen.getByText('Food safety (FSSAI)')).toBeInTheDocument()
    expect(screen.getByText('Legal Metrology')).toBeInTheDocument()
    expect(screen.getByLabelText('Ingredients')).toHaveAttribute('aria-required', 'true')
    expect(screen.getByLabelText('Net quantity')).toHaveAttribute('aria-required', 'true')
    expect(screen.getByLabelText('Country of origin (imports)')).not.toHaveAttribute('aria-required')
    await choose('Category', 'Festive hampers and seasonal gift assortments')
    expect(screen.queryByText('Food safety (FSSAI)')).not.toBeInTheDocument()
    expect(screen.queryByLabelText('Ingredients')).not.toBeInTheDocument()
    expect(screen.getByLabelText('Net quantity')).toHaveAttribute('aria-required', 'true')
    await choose('Category', 'Household (global)')
    expect(screen.getByText('No compliance fields for this category.')).toBeInTheDocument()
    expect(screen.queryByLabelText('Net quantity')).not.toBeInTheDocument()
  })

  it('UI-T-075: saving Food with empty required fields marks them and sends nothing (AC REQ-083 #1)', async () => {
    const api = serveProducts()
    renderApp('/products/new')
    await fillBasics()
    await create()
    expect(await screen.findByText('Enter ingredients.')).toBeInTheDocument()
    expect(screen.getByLabelText('Ingredients')).toHaveAttribute('aria-invalid', 'true')
    expect(api.writes()).toHaveLength(0)
  })

  it('UI-T-075: a missing FSSAI licence shows a warning with a link for the Company Admin; saving is still allowed', async () => {
    const api = serveProducts({ overrides: { fssaiLicenceConfigured: false } })
    const { router } = renderApp('/products/new')
    await fillBasics()
    expect(await screen.findByText('FSSAI licence number not set.')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Add it in the company settings' })).toHaveAttribute('href', '/settings/company')
    await fillFood()
    await create()
    await waitFor(() => expect(router.state.location.pathname).toBe('/products'))
    expect(api.writes()).toHaveLength(1)
  })

  it('UI-T-075: a licence warning for staff asks them to tell the Company Admin', async () => {
    serveProducts({ roleKind: 'staff', grants: allGrants(['view', 'create']), overrides: { fssaiLicenceConfigured: false } })
    renderApp('/products/new')
    await choose('Category', 'Food > Spice mixes')
    expect(screen.getByText(/Ask the Company Admin to add it/)).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Add it in the company settings' })).not.toBeInTheDocument()
  })

  it('UI-T-075: a 400 on compliance.ingredients is shown on the Ingredients field', async () => {
    serveProducts()
    server.use(http.post('*/v1/products', () => problem(400, 'validation-failed', 'Not valid', { errors: { 'compliance.ingredients': ['Ingredients are too long.'] } }), { once: true }))
    renderApp('/products/new')
    await fillBasics()
    await fillFood()
    await create()
    expect(await screen.findByText('Ingredients are too long.')).toBeInTheDocument()
    await waitFor(() => expect(screen.getByLabelText('Ingredients')).toHaveFocus())
  })
})

describe('UI-T-076: ProductImages', () => {
  it('UI-T-076: a 3 MB image is refused before it is sent', async () => {
    const api = serveProducts()
    renderApp('/products/new')
    const big = png('big.png')
    Object.defineProperty(big, 'size', { value: 3 * 1024 * 1024 })
    await userEvent.upload(await screen.findByLabelText('Add images'), big)
    expect(await screen.findByText(/big\.png is too large\. Up to 2 MB per image\./)).toBeInTheDocument()
    expect(api.calls.some((entry) => entry.call === 'POST /v1/files')).toBe(false)
  })

  it('UI-T-076: adding is disabled at 8 images; the 413 of the server names the limit', async () => {
    serveProducts()
    renderApp('/products/new')
    const input = await screen.findByLabelText('Add images')
    await userEvent.upload(input, Array.from({ length: 8 }, (_, index) => png(`tin-${index}.png`)))
    await waitFor(() => expect(screen.getAllByRole('img')).toHaveLength(8))
    expect(screen.getByLabelText('Add images')).toBeDisabled()
    expect(screen.getByText(/The limit of 8 images is reached/)).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Remove image 8' }))
    expect(screen.getByLabelText('Add images')).toBeEnabled()
    server.use(http.post('*/v1/files', () => problem(413, 'payload-too-large', 'Too large', { maxBytes: 2097152 }), { once: true }))
    await userEvent.upload(screen.getByLabelText('Add images'), png('late.png'))
    expect(await screen.findByText('The image is larger than the limit. Up to 2 MB per image.')).toBeInTheDocument()
  })

  it('UI-T-076: the order is sent to setProductImages with the version the save returned; the first image is the main one', async () => {
    const api = serveProducts()
    renderApp(`/products/${productId(1)}`)
    expect(await screen.findByText('Main image')).toBeInTheDocument()
    await userEvent.upload(await screen.findByLabelText('Add images'), [png('a.png'), png('b.png')])
    await waitFor(() => expect(screen.getAllByRole('img')).toHaveLength(3))
    const before = api.products.products[0]?.images.map((image) => image.fileId) ?? []
    await userEvent.click(screen.getByRole('button', { name: 'Move image 3 earlier' }))
    await userEvent.click(screen.getByRole('button', { name: 'Remove image 1' }))
    await userEvent.click(screen.getByRole('button', { name: 'Save product' }))
    await waitFor(() => expect(api.writes().some((entry) => entry.call === `PUT /v1/products/${productId(1)}/images`)).toBe(true))
    const images = api.writes().find((entry) => entry.call === `PUT /v1/products/${productId(1)}/images`)?.body as { fileIds: string[]; version: number }
    expect(images.version).toBe(2) // the update made version 2
    expect(images.fileIds).toHaveLength(2)
    expect(images.fileIds).not.toContain(before[0])
    const order = api.writes().map((entry) => entry.call)
    expect(order.indexOf(`PUT /v1/products/${productId(1)}`)).toBeGreaterThan(-1)
    expect(order.indexOf(`PUT /v1/products/${productId(1)}`)).toBeLessThan(order.indexOf(`PUT /v1/products/${productId(1)}/images`))
  })
})

describe('UI-T-045: product form states', () => {
  it('UI-T-045: a product in use cannot be deleted and offers Deactivate instead; the unit is locked once stock moved', async () => {
    const api = serveProducts()
    renderApp(`/products/${productId(1)}`)
    expect(await screen.findByRole('combobox', { name: 'Unit' })).toBeDisabled()
    expect(screen.getByText('The unit cannot change once stock has moved.')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Delete product' }))
    await userEvent.click(await within(await screen.findByRole('alertdialog')).findByRole('button', { name: 'Delete product' }))
    expect(await screen.findByText(/cannot be deleted/)).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Deactivate instead' }))
    await waitFor(() => expect(api.writes().some((entry) => entry.call === `PUT /v1/products/${productId(1)}`)).toBe(true))
    expect(api.writes().find((entry) => entry.call === `PUT /v1/products/${productId(1)}`)?.body).toMatchObject({ active: false })
  })

  it('UI-T-045: without view access to Categories or Units the form asks for it instead of a load error; Brands may be missing', async () => {
    serveProducts()
    server.use(http.get('*/v1/units', () => problem(403, 'forbidden', 'Forbidden')))
    renderApp('/products/new')
    expect(await screen.findByText('Ask your admin to give you view access to Categories and Units.')).toBeInTheDocument()
    expect(screen.queryByText(/could not be loaded/)).not.toBeInTheDocument()
    cleanup()
    resetSession()
    serveProducts()
    server.use(http.get('*/v1/categories', () => problem(403, 'forbidden', 'Forbidden')))
    renderApp('/products/new')
    expect(await screen.findByText('Ask your admin to give you view access to Categories and Units.')).toBeInTheDocument()
    cleanup()
    resetSession()
    serveProducts()
    server.use(http.get('*/v1/categories', () => problem(403, 'forbidden', 'Forbidden')))
    renderApp(`/products/${productId(1)}`) // editing still needs both
    expect(await screen.findByText('Ask your admin to give you view access to Categories and Units.')).toBeInTheDocument()
    cleanup()
    resetSession()
    serveProducts()
    server.use(http.get('*/v1/brands', () => problem(403, 'forbidden', 'Forbidden')))
    renderApp('/products/new')
    expect(await screen.findByLabelText('Name')).toBeInTheDocument()
    expect(screen.queryByText(/could not be loaded/)).not.toBeInTheDocument()
  })

  it('UI-T-045: with only products view the product opens read-only from its own names, without the master lists', async () => {
    serveProducts({ roleKind: 'staff', grants: [{ module: 'products', actions: ['view'] }] })
    server.use(...['categories', 'units', 'brands'].map((list) => http.get(`*/v1/${list}`, () => problem(403, 'forbidden', 'Forbidden'))))
    renderApp(`/products/${productId(1)}`)
    expect(await screen.findByText('You can see this product but not change it.')).toBeInTheDocument()
    expect(screen.getByLabelText('Name')).toHaveValue('Masala Mix 200 g')
    expect(screen.getByRole('combobox', { name: 'Category' })).toHaveTextContent('Spice mixes')
    expect(screen.getByRole('combobox', { name: 'Unit' })).toHaveTextContent(/^pcs$/)
    expect(screen.getByLabelText('Ingredients')).toHaveValue('Coriander, cumin, turmeric')
    expect(screen.getByLabelText('Ingredients')).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Print labels' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /^(Save|Delete)/ })).not.toBeInTheDocument()
    expect(screen.queryByText(/view access to Categories/)).not.toBeInTheDocument()
  })

  it('UI-T-045: a user without edit sees the product read-only; a missing product shows the error', async () => {
    serveProducts({ roleKind: 'staff', grants: allGrants(['view']) })
    renderApp(`/products/${productId(2)}`)
    expect(await screen.findByText('You can see this product but not change it.')).toBeInTheDocument()
    expect(screen.getByLabelText('Name')).toBeDisabled()
    expect(screen.queryByRole('button', { name: 'Save product' })).not.toBeInTheDocument()
    cleanup()
    resetSession()
    renderApp('/products/0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f9999')
    expect(await screen.findByRole('button', { name: 'Retry' })).toBeInTheDocument()
  })
})

describe('UI-T-045: leaving an unchanged product', () => {
  it('UI-T-045: a Food product with unfilled compliance fields asks only when something differs', async () => {
    const api = serveProducts()
    const food = api.products.products[0]!
    delete food.compliance!.allergens
    renderApp(`/products/${food.id}`)
    await screen.findByLabelText('Allergens')
    // Changed and changed back: a change event makes the form compare itself with what it was opened with.
    const website = screen.getByRole('switch', { name: 'Visible on website' })
    await userEvent.click(website)
    await userEvent.click(website)
    await userEvent.click(screen.getAllByRole('link', { name: 'Products' })[0]!)
    expect(await screen.findByRole('table', { name: 'Products' })).toBeInTheDocument()
    expect(screen.queryByText('Discard unsaved changes?')).not.toBeInTheDocument()
    cleanup()
    resetSession()
    renderApp(`/products/${food.id}`)
    await userEvent.type(await screen.findByLabelText('Allergens'), 'Mustard')
    await userEvent.click(screen.getAllByRole('link', { name: 'Products' })[0]!)
    expect(await screen.findByText('Discard unsaved changes?')).toBeInTheDocument()
  })
})
