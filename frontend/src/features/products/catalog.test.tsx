import { describe, expect, it, vi } from 'vitest'
import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { category, page, product, signedInAs } from '@/test/fixtures'
import { renderApp } from '@/test/render'
import { api, problem, server } from '@/test/server'

function catalogHandlers(onList?: (url: URL) => void) {
  return [
    http.get(api('/products'), ({ request }) => {
      const url = new URL(request.url)
      onList?.(url)
      return HttpResponse.json(page([product(), product({ id: 'prod-2', name: 'USB-C Dock', sku: 'DOCK-1', stockQuantity: 0 })], { totalCount: 25 }))
    }),
    http.get(api('/categories'), () => HttpResponse.json(page([category(), category({ id: 'cat-2', name: 'Office', isActive: false })]))),
  ]
}

async function openRowMenu(user: ReturnType<typeof userEvent.setup>, rowLabel: string) {
  await user.click(await screen.findByRole('button', { name: `Actions for ${rowLabel}` }))
}

describe('products page', () => {
  it('renders API rows, stock warnings and sends search, filter, sort and paging to the API', async () => {
    const user = userEvent.setup()
    const requests: URL[] = []
    server.use(signedInAs('Manager'), ...catalogHandlers((url) => requests.push(url)))

    renderApp('/products')

    expect(await screen.findByText('Wireless Mouse')).toBeInTheDocument()
    expect(screen.getByText(/out of stock/i)).toBeInTheDocument()
    expect(screen.getByText(/showing/i)).toHaveTextContent('Showing 1–10 of 25')

    await user.type(screen.getByRole('searchbox', { name: /search products/i }), 'mouse')
    await waitFor(() => expect(requests.at(-1)?.searchParams.get('search')).toBe('mouse'))

    await user.selectOptions(screen.getByRole('combobox', { name: 'Category' }), 'cat-1')
    await waitFor(() => expect(requests.at(-1)?.searchParams.get('categoryId')).toBe('cat-1'))

    await user.click(screen.getByRole('button', { name: /^price/i }))
    await waitFor(() => expect(requests.at(-1)?.searchParams.get('sortBy')).toBe('price'))
    expect(requests.at(-1)?.searchParams.get('sortDirection')).toBe('asc')

    await user.click(screen.getByRole('button', { name: /next page/i }))
    await waitFor(() => expect(requests.at(-1)?.searchParams.get('page')).toBe('2'))
    // Filters survive paging.
    expect(requests.at(-1)?.searchParams.get('search')).toBe('mouse')
  })

  it('validates the product form on the client', async () => {
    const user = userEvent.setup()
    const creates = vi.fn()
    server.use(signedInAs('Admin'), ...catalogHandlers(), http.post(api('/products'), () => (creates(), HttpResponse.json(product()))))

    renderApp('/products')
    await user.click(await screen.findByRole('button', { name: /new product/i }))
    const dialog = await screen.findByRole('dialog', { name: /new product/i })
    await user.click(within(dialog).getByRole('button', { name: /create product/i }))

    expect(await within(dialog).findByText('Enter a product name.')).toBeInTheDocument()
    expect(within(dialog).getByText('Enter a SKU.')).toBeInTheDocument()
    expect(within(dialog).getByText('Choose a category.')).toBeInTheDocument()
    expect(within(dialog).getByText('Enter a price.')).toBeInTheDocument()

    await user.type(within(dialog).getByLabelText('Price'), '-1')
    await user.type(within(dialog).getByLabelText('SKU'), 'bad sku!')
    await user.click(within(dialog).getByRole('button', { name: /create product/i }))
    expect(await within(dialog).findByText('The price cannot be negative.')).toBeInTheDocument()
    expect(within(dialog).getByText(/use letters, digits/i)).toBeInTheDocument()

    await user.clear(within(dialog).getByLabelText('Price'))
    await user.type(within(dialog).getByLabelText('Price'), '1.005')
    await user.click(within(dialog).getByRole('button', { name: /create product/i }))
    expect(await within(dialog).findByText('Use at most two decimal places.')).toBeInTheDocument()

    // Inactive categories are not offered for new products.
    expect(within(within(dialog).getByLabelText('Category')).queryByRole('option', { name: /office/i })).toBeNull()
    expect(creates).not.toHaveBeenCalled()
  })

  it('creates a product with the exact request contract and shows a duplicate SKU on its field', async () => {
    const user = userEvent.setup()
    const bodies: unknown[] = []
    let duplicate = true
    server.use(
      signedInAs('Admin'),
      ...catalogHandlers(),
      http.post(api('/products'), async ({ request }) => {
        bodies.push(await request.json())
        return duplicate
          ? problem(409, 'A product with this SKU already exists.', { code: 'product.duplicate_sku' })
          : HttpResponse.json(product({ name: 'Keyboard', sku: 'KB-1' }), { status: 201 })
      }),
    )

    renderApp('/products')
    await user.click(await screen.findByRole('button', { name: /new product/i }))
    const dialog = await screen.findByRole('dialog', { name: /new product/i })
    await user.type(within(dialog).getByLabelText('Name'), 'Keyboard')
    await user.type(within(dialog).getByLabelText('SKU'), 'kb-1')
    await user.selectOptions(within(dialog).getByLabelText('Category'), 'cat-1')
    await user.type(within(dialog).getByLabelText('Price'), '89.5')
    await user.type(within(dialog).getByLabelText('Opening stock'), '12')
    await user.click(within(dialog).getByRole('button', { name: /create product/i }))

    expect(await within(dialog).findByText('A product with this SKU already exists.')).toBeInTheDocument()
    expect(within(dialog).getByLabelText('SKU')).toHaveAttribute('aria-invalid', 'true')
    expect(bodies[0]).toEqual({ name: 'Keyboard', sku: 'kb-1', categoryId: 'cat-1', price: 89.5, description: null, initialStock: 12 })

    duplicate = false
    await user.click(within(dialog).getByRole('button', { name: /create product/i }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(await screen.findByText('Product created')).toBeInTheDocument()
  })

  it('adjusts stock with a relative change and reports insufficient stock from the API', async () => {
    const user = userEvent.setup()
    const changes: unknown[] = []
    server.use(
      signedInAs('Manager'),
      ...catalogHandlers(),
      http.patch(api('/products/prod-1/stock'), async ({ request }) => {
        changes.push(await request.json())
        return problem(409, 'The adjustment would make stock negative; only 40 units are in stock.', { code: 'product.insufficient_stock' })
      }),
    )

    renderApp('/products')
    await openRowMenu(user, 'Wireless Mouse')
    await user.click(screen.getByRole('menuitem', { name: /adjust stock/i }))
    const dialog = await screen.findByRole('dialog', { name: /adjust stock/i })
    await user.click(within(dialog).getByText('Remove stock'))
    await user.type(within(dialog).getByLabelText('Quantity'), '50')

    expect(within(dialog).getByText(/stock after adjustment/i)).toHaveTextContent('-10')
    await user.click(within(dialog).getByRole('button', { name: /apply adjustment/i }))

    expect(await within(dialog).findByRole('alert')).toHaveTextContent(/only 40 units are in stock/i)
    expect(changes).toEqual([{ quantityChange: -50 }])
  })

  it('asks for confirmation before deactivating and reflects the API result', async () => {
    const user = userEvent.setup()
    const statusCalls: unknown[] = []
    server.use(
      signedInAs('Admin'),
      ...catalogHandlers(),
      http.patch(api('/products/prod-1/status'), async ({ request }) => {
        statusCalls.push(await request.json())
        return HttpResponse.json(product({ isActive: false }))
      }),
    )

    renderApp('/products')
    await openRowMenu(user, 'Wireless Mouse')
    await user.click(screen.getByRole('menuitem', { name: 'Deactivate' }))
    const dialog = await screen.findByRole('dialog', { name: /deactivate product/i })
    expect(statusCalls).toHaveLength(0)

    await user.click(within(dialog).getByRole('button', { name: 'Deactivate' }))
    await waitFor(() => expect(statusCalls).toEqual([{ isActive: false }]))
    expect(await screen.findByText('Product deactivated')).toBeInTheDocument()
  })

  it('shows a 403 access-denied page to staff (catalog management is for managers)', async () => {
    server.use(signedInAs('Staff'))

    renderApp('/products')

    expect(await screen.findByRole('heading', { name: /access denied/i })).toBeInTheDocument()
  })
})

describe('categories page', () => {
  it('validates the form and maps a duplicate name from the API to the name field', async () => {
    const user = userEvent.setup()
    server.use(
      signedInAs('Manager'),
      http.get(api('/categories'), () => HttpResponse.json(page([category()]))),
      http.post(api('/categories'), () => problem(409, 'A category with this name already exists.', { code: 'category.duplicate_name' })),
    )

    renderApp('/categories')
    await user.click(await screen.findByRole('button', { name: /new category/i }))
    const dialog = await screen.findByRole('dialog', { name: /new category/i })

    await user.click(within(dialog).getByRole('button', { name: /create category/i }))
    expect(await within(dialog).findByText('Enter a category name.')).toBeInTheDocument()

    await user.type(within(dialog).getByLabelText('Name'), 'Peripherals')
    await user.click(within(dialog).getByRole('button', { name: /create category/i }))
    expect(await within(dialog).findByText('A category with this name already exists.')).toBeInTheDocument()
    expect(within(dialog).getByLabelText('Name')).toHaveAttribute('aria-invalid', 'true')
  })

  it('edits a category with the existing values prefilled', async () => {
    const user = userEvent.setup()
    const bodies: unknown[] = []
    server.use(
      signedInAs('Admin'),
      http.get(api('/categories'), () => HttpResponse.json(page([category()]))),
      http.put(api('/categories/cat-1'), async ({ request }) => {
        bodies.push(await request.json())
        return HttpResponse.json(category({ name: 'Computer Peripherals' }))
      }),
    )

    renderApp('/categories')
    await user.click(await screen.findByRole('button', { name: 'Actions for Peripherals' }))
    await user.click(screen.getByRole('menuitem', { name: 'Edit' }))
    const dialog = await screen.findByRole('dialog', { name: /edit category/i })
    const name = within(dialog).getByLabelText('Name')
    expect(name).toHaveValue('Peripherals')
    await user.clear(name)
    await user.type(name, 'Computer Peripherals')
    await user.click(within(dialog).getByRole('button', { name: /save changes/i }))

    await waitFor(() => expect(bodies).toEqual([{ name: 'Computer Peripherals', description: 'Mice and keyboards' }]))
    expect(await screen.findByText('Category updated')).toBeInTheDocument()
  })

  it('shows an error state with retry when the list fails', async () => {
    const user = userEvent.setup()
    let fail = true
    server.use(
      signedInAs('Admin'),
      http.get(api('/categories'), () => (fail ? HttpResponse.error() : HttpResponse.json(page([category()])))),
    )

    renderApp('/categories')
    expect(await screen.findByText(/cannot reach the adminflow server/i)).toBeInTheDocument()

    fail = false
    await user.click(screen.getByRole('button', { name: /try again/i }))
    expect(await screen.findByText('Peripherals')).toBeInTheDocument()
  })
})
