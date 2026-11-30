import { lazy } from 'react'
import { createBrowserRouter, Navigate, type RouteObject } from 'react-router-dom'
import { NotFoundPage } from '@/components/shared/StatusPages'
import { GuestOnly, RequireAuth, RequirePermission } from '@/features/auth/components/RouteGuards'
import { LoginPage } from '@/features/auth/pages/LoginPage'
import { AppLayout, type RouteHandle } from '@/layouts/AppLayout'

// Pages are code-split; the dashboard chunk carries the charting library.
const DashboardPage = lazy(() => import('@/features/dashboard/pages/DashboardPage'))
const UsersPage = lazy(() => import('@/features/users/pages/UsersPage'))
const ProductsPage = lazy(() => import('@/features/products/pages/ProductsPage'))
const CategoriesPage = lazy(() => import('@/features/categories/pages/CategoriesPage'))
const CustomersPage = lazy(() => import('@/features/customers/pages/CustomersPage'))
const OrdersPage = lazy(() => import('@/features/orders/pages/OrdersPage'))
const ProfilePage = lazy(() => import('@/features/profile/pages/ProfilePage'))

const handle = (title: string): RouteHandle => ({ title })

export const routes: RouteObject[] = [
  { path: '/', element: <Navigate to="/dashboard" replace /> },
  {
    element: <GuestOnly />,
    children: [{ path: '/login', element: <LoginPage /> }],
  },
  {
    element: <RequireAuth />,
    children: [
      {
        element: <AppLayout />,
        children: [
          {
            path: '/dashboard',
            handle: handle('Dashboard'),
            element: (
              <RequirePermission permission="viewDashboard">
                <DashboardPage />
              </RequirePermission>
            ),
          },
          {
            path: '/users',
            handle: handle('Users'),
            element: (
              <RequirePermission permission="manageUsers">
                <UsersPage />
              </RequirePermission>
            ),
          },
          {
            path: '/products',
            handle: handle('Products'),
            element: (
              <RequirePermission permission="manageProducts">
                <ProductsPage />
              </RequirePermission>
            ),
          },
          {
            path: '/categories',
            handle: handle('Categories'),
            element: (
              <RequirePermission permission="manageProducts">
                <CategoriesPage />
              </RequirePermission>
            ),
          },
          {
            path: '/customers',
            handle: handle('Customers'),
            element: (
              <RequirePermission permission="viewCustomers">
                <CustomersPage />
              </RequirePermission>
            ),
          },
          {
            path: '/orders',
            handle: handle('Orders'),
            element: (
              <RequirePermission permission="processOrders">
                <OrdersPage />
              </RequirePermission>
            ),
          },
          { path: '/profile', handle: handle('Profile'), element: <ProfilePage /> },
          { path: '*', handle: handle('Not found'), element: <NotFoundPage /> },
        ],
      },
    ],
  },
]

export const createAppRouter = () => createBrowserRouter(routes)
