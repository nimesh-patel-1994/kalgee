import { lazy } from 'react'

// Route-level code splitting (stack-react): each feature page is loaded on demand, behind the shell's Suspense skeleton.
export const DashboardPage = lazy(() => import('@/features/dashboard/DashboardPage'))
export const LoginPage = lazy(() => import('@/features/auth/LoginPage'))
export const ForgotPasswordPage = lazy(() => import('@/features/auth/ForgotPasswordPage'))
export const ResetPasswordPage = lazy(() => import('@/features/auth/ResetPasswordPage'))
export const ChangePasswordPage = lazy(() => import('@/features/auth/ChangePasswordPage'))
export const SessionsPage = lazy(() => import('@/features/auth/SessionsPage'))
