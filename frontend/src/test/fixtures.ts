import { http, HttpResponse } from 'msw'
import type { Category } from '@/features/categories/api'
import type { Customer } from '@/features/customers/api'
import type { OrderDetails, OrderSummary } from '@/features/orders/api'
import type { Product } from '@/features/products/api'
import type { UserDetails } from '@/features/users/api'
import type { PagedResult, RoleName } from '@/types/api'
import { api, makeAuthResponse } from './server'

/** Test-only API shapes; the application never contains mock data. */
export function page<T>(items: T[], overrides: Partial<PagedResult<T>> = {}): PagedResult<T> {
  const totalCount = overrides.totalCount ?? items.length
  const pageSize = overrides.pageSize ?? 10
  const pageNumber = overrides.page ?? 1
  const totalPages = Math.ceil(totalCount / pageSize)
  return { items, page: pageNumber, pageSize, totalCount, totalPages, hasPreviousPage: pageNumber > 1, hasNextPage: pageNumber < totalPages, ...overrides }
}

const stamp = '2026-11-20T10:00:00Z'

export const category = (overrides: Partial<Category> = {}): Category => ({
  id: 'cat-1',
  name: 'Peripherals',
  description: 'Mice and keyboards',
  isActive: true,
  productCount: 2,
  createdAt: stamp,
  updatedAt: stamp,
  ...overrides,
})

export const product = (overrides: Partial<Product> = {}): Product => ({
  id: 'prod-1',
  name: 'Wireless Mouse',
  sku: 'WM-100',
  description: null,
  price: 24.99,
  stockQuantity: 40,
  isActive: true,
  categoryId: 'cat-1',
  categoryName: 'Peripherals',
  createdAt: stamp,
  updatedAt: stamp,
  ...overrides,
})

export const customer = (overrides: Partial<Customer> = {}): Customer => ({
  id: 'cust-1',
  firstName: 'Jordan',
  lastName: 'Rivera',
  email: 'jordan@example.test',
  phoneNumber: '+1 555 0101',
  address: null,
  city: 'Austin',
  country: 'USA',
  isActive: true,
  orderCount: 0,
  createdAt: stamp,
  updatedAt: stamp,
  ...overrides,
})

export const orderSummary = (overrides: Partial<OrderSummary> = {}): OrderSummary => ({
  id: 'ord-1',
  orderNumber: 'ORD-20261130-AAAA1111',
  customerId: 'cust-1',
  customerName: 'Jordan Rivera',
  orderDate: stamp,
  status: 'Pending',
  itemCount: 1,
  totalAmount: 82.47,
  ...overrides,
})

export const orderDetails = (overrides: Partial<OrderDetails> = {}): OrderDetails => ({
  id: 'ord-1',
  orderNumber: 'ORD-20261130-AAAA1111',
  customer: { id: 'cust-1', firstName: 'Jordan', lastName: 'Rivera', email: 'jordan@example.test' },
  orderDate: stamp,
  status: 'Pending',
  allowedTransitions: ['Confirmed', 'Cancelled'],
  subtotal: 74.97,
  tax: 7.5,
  totalAmount: 82.47,
  notes: null,
  items: [{ id: 'item-1', productId: 'prod-1', productName: 'Wireless Mouse', sku: 'WM-100', quantity: 3, unitPrice: 24.99, lineTotal: 74.97 }],
  createdAt: stamp,
  updatedAt: stamp,
  ...overrides,
})

export const userDetails = (overrides: Partial<UserDetails> = {}): UserDetails => ({
  id: 'user-2',
  firstName: 'Sam',
  lastName: 'Lee',
  email: 'sam@example.test',
  isActive: true,
  isLockedOut: false,
  roles: ['Staff'],
  createdAt: stamp,
  updatedAt: stamp,
  ...overrides,
})

/** Signs the test session in with the given role (session restore via refresh). */
export const signedInAs = (role: RoleName) => http.post(api('/auth/refresh'), () => HttpResponse.json(makeAuthResponse([role])))
