import { createBrowserRouter, type RouteObject } from 'react-router'
import RouteError from '@/features/shell/RouteError'
import NotFoundPage from '@/features/shell/NotFoundPage'
import { AppShell } from './AppShell'
import { DashboardPage } from './lazy-pages'

export const routes: RouteObject[] = [
  {
    path: '/',
    element: <AppShell />,
    errorElement: <RouteError />,
    children: [
      { index: true, element: <DashboardPage /> },
      { path: '*', element: <NotFoundPage /> },
    ],
  },
]

export const createAppRouter = () => createBrowserRouter(routes)
