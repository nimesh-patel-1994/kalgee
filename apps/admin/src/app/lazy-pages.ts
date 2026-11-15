import { lazy } from 'react'

// Route-level code splitting (stack-react): each feature page is loaded on demand, behind the shell's Suspense skeleton.
export const DashboardPage = lazy(() => import('@/features/dashboard/DashboardPage'))
