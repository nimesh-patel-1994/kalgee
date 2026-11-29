import { lazy } from 'react'

// Route-level code splitting (stack-react): each feature page is loaded on demand, behind the shell's Suspense skeleton.
export const DashboardPage = lazy(() => import('@/features/dashboard/DashboardPage'))
export const LoginPage = lazy(() => import('@/features/auth/LoginPage'))
export const ForgotPasswordPage = lazy(() => import('@/features/auth/ForgotPasswordPage'))
export const ResetPasswordPage = lazy(() => import('@/features/auth/ResetPasswordPage'))
export const ChangePasswordPage = lazy(() => import('@/features/auth/ChangePasswordPage'))
export const SessionsPage = lazy(() => import('@/features/auth/SessionsPage'))
export const ProfilePage = lazy(() => import('@/features/profile/ProfilePage'))
export const StaffListPage = lazy(() => import('@/features/staff/StaffListPage'))
export const StaffFormPage = lazy(() => import('@/features/staff/StaffFormPage'))
export const RolesPage = lazy(() => import('@/features/access/RolesPage'))
export const RoleFormPage = lazy(() => import('@/features/access/RoleFormPage'))
export const AdminRolesPage = lazy(() => import('@/features/platform-roles/AdminRolesPage'))
export const AdminRoleFormPage = lazy(() => import('@/features/platform-roles/AdminRoleFormPage'))
export const CompaniesPage = lazy(() => import('@/features/platform-companies/CompaniesPage'))
export const CompanyFormPage = lazy(() => import('@/features/platform-companies/CompanyFormPage'))
export const CompanyDetailPage = lazy(() => import('@/features/platform-companies/CompanyDetailPage'))
