import { createBrowserRouter, type RouteObject } from 'react-router'
import { AuthLayout } from '@/features/auth/AuthLayout'
import RouteError from '@/features/shell/RouteError'
import NotFoundPage from '@/features/shell/NotFoundPage'
import { AppShell } from './AppShell'
import { ProtectedRoute } from './guards'
import { ChangePasswordPage, DashboardPage, ForgotPasswordPage, LoginPage, ResetPasswordPage, SessionsPage } from './lazy-pages'

export const routes: RouteObject[] = [
  {
    // Signed-in area (UI-003): everything inside the shell needs a session.
    path: '/',
    element: (
      <ProtectedRoute>
        <AppShell />
      </ProtectedRoute>
    ),
    errorElement: <RouteError />,
    children: [
      { index: true, element: <DashboardPage /> },
      { path: 'profile/password', element: <ChangePasswordPage /> },
      { path: 'profile/sessions', element: <SessionsPage /> },
      { path: '*', element: <NotFoundPage /> },
    ],
  },
  {
    // Anonymous screens (UI-004, UI-005).
    element: <AuthLayout />,
    errorElement: <RouteError />,
    children: [
      { path: '/login', element: <LoginPage /> },
      { path: '/forgot-password', element: <ForgotPasswordPage /> },
      { path: '/reset-password', element: <ResetPasswordPage /> },
    ],
  },
]

export const createAppRouter = () => createBrowserRouter(routes)
