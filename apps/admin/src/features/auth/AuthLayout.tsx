// UI-004 / UI-005: frame of the signed-out screens (login, forgot password, reset / set password).
import { Suspense } from 'react'
import { Outlet } from 'react-router'
import { Spinner } from '@/shared/ui/spinner'

export function AuthLayout() {
  return (
    <div className="flex min-h-screen flex-col items-center bg-muted px-4 py-12">
      <main className="w-full max-w-sm space-y-6 rounded-lg border bg-card p-6">
        <p className="text-xl font-semibold text-primary">Kalgee</p>
        <Suspense fallback={<Spinner label="Loading" />}>
          <Outlet />
        </Suspense>
      </main>
    </div>
  )
}
