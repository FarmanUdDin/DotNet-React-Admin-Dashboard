import { lazy, type ReactNode } from 'react'
import { createBrowserRouter, Navigate, type RouteObject } from 'react-router-dom'
import { NotFoundPage } from '@/components/shared/StatusPages'
import { GuestOnly, RequireAuth, RequirePermission } from '@/features/auth/components/RouteGuards'
import { LoginPage } from '@/features/auth/pages/LoginPage'
import type { Permission } from '@/features/auth/permissions'
import { AppLayout } from '@/layouts/AppLayout'
import type { RouteHandle } from '@/layouts/route-handle'

// Pages are code-split; the dashboard chunk carries the charting library.
const DashboardPage = lazy(() => import('@/features/dashboard/pages/DashboardPage'))
const UsersPage = lazy(() => import('@/features/users/pages/UsersPage'))
const ProductsPage = lazy(() => import('@/features/products/pages/ProductsPage'))
const CategoriesPage = lazy(() => import('@/features/categories/pages/CategoriesPage'))
const CustomersPage = lazy(() => import('@/features/customers/pages/CustomersPage'))
const CustomerDetailsPage = lazy(() => import('@/features/customers/pages/CustomerDetailsPage'))
const OrdersPage = lazy(() => import('@/features/orders/pages/OrdersPage'))
const OrderDetailsPage = lazy(() => import('@/features/orders/pages/OrderDetailsPage'))
const NewOrderPage = lazy(() => import('@/features/orders/pages/NewOrderPage'))
const ProfilePage = lazy(() => import('@/features/profile/pages/ProfilePage'))
const SetupPasswordPage = lazy(() => import('@/features/auth/pages/SetupPasswordPage'))

const handle = (title: string): RouteHandle => ({ title })

/** Wraps a page in its permission guard (UX only: the API authorizes every request itself). */
const guarded = (permission: Permission, page: ReactNode) => <RequirePermission permission={permission}>{page}</RequirePermission>

export const routes: RouteObject[] = [
  { path: '/', element: <Navigate to="/dashboard" replace /> },
  {
    element: <GuestOnly />,
    children: [{ path: '/login', element: <LoginPage /> }],
  },
  // Public: invited users have no session yet.
  { path: '/setup-password', element: <SetupPasswordPage /> },
  {
    element: <RequireAuth />,
    children: [
      {
        element: <AppLayout />,
        children: [
          { path: '/dashboard', handle: handle('Dashboard'), element: guarded('viewDashboard', <DashboardPage />) },
          { path: '/users', handle: handle('Users'), element: guarded('manageUsers', <UsersPage />) },
          { path: '/products', handle: handle('Products'), element: guarded('manageProducts', <ProductsPage />) },
          { path: '/categories', handle: handle('Categories'), element: guarded('manageProducts', <CategoriesPage />) },
          {
            path: '/customers',
            handle: handle('Customers'),
            children: [
              { index: true, element: guarded('viewCustomers', <CustomersPage />) },
              { path: ':id', handle: handle('Customer details'), element: guarded('viewCustomers', <CustomerDetailsPage />) },
            ],
          },
          {
            path: '/orders',
            handle: handle('Orders'),
            children: [
              { index: true, element: guarded('processOrders', <OrdersPage />) },
              { path: 'new', handle: handle('New order'), element: guarded('processOrders', <NewOrderPage />) },
              { path: ':id', handle: handle('Order details'), element: guarded('processOrders', <OrderDetailsPage />) },
            ],
          },
          { path: '/profile', handle: handle('Profile'), element: <ProfilePage /> },
          { path: '*', handle: handle('Not found'), element: <NotFoundPage /> },
        ],
      },
    ],
  },
]

export const createAppRouter = () => createBrowserRouter(routes)
