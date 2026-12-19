// Renders the real route tree with the app's providers on a memory router (UI-003..UI-008 tests).
import { QueryClientProvider } from '@tanstack/react-query'
import { render } from '@testing-library/react'
import { RouterProvider, createMemoryRouter } from 'react-router'
import { startSession } from '@/api/session'
import { AuthProvider } from '@/app/AuthProvider'
import { createQueryClient } from '@/app/query-client'
import { routes } from '@/app/router'
import { Toaster } from '@/shared/ui/sonner'
import { TooltipProvider } from '@/shared/ui/tooltip'
import { tokenResponse } from './handlers'
// The routes load these pages lazily. Import them with the test file, so a cold on-demand transform under load
// does not run inside a test's waiting time (it exceeded the 1 s default of `findBy*`).
import '@/features/auth/ChangePasswordPage'
import '@/features/billing/BillingPage'
import '@/features/auth/ForgotPasswordPage'
import '@/features/auth/LoginPage'
import '@/features/auth/ResetPasswordPage'
import '@/features/auth/SessionsPage'
import '@/features/dashboard/DashboardPage'
import '@/features/platform-companies/CompaniesPage'
import '@/features/platform-companies/CompanyDetailPage'
import '@/features/platform-companies/CompanyFormPage'
import '@/features/access/RoleFormPage'
import '@/features/access/RolesPage'
import '@/features/platform-roles/AdminRoleFormPage'
import '@/features/platform-roles/AdminRolesPage'
import '@/features/profile/ProfilePage'
import '@/features/staff/StaffFormPage'
import '@/features/staff/StaffListPage'
import '@/features/subscriptions/PlanFormPage'
import '@/features/subscriptions/PlansPage'
import '@/features/billing/CompanySubscriptionPage'
import '@/features/platform-dashboard/PlatformDashboardPage'
import '@/features/announcements/AnnouncementsPage'
import '@/features/categories/CategoriesPage'
import '@/features/settings/PlatformSettingsPage'
import '@/features/activity/ActivityPage'
import '@/features/offboarding/OffboardingPage'
import '@/features/company-settings/CompanySettingsPage'
import '@/features/company-settings/MasterConfigurationPage'
import '@/features/masters/UnitsPage'
import '@/features/masters/CompanyCategoriesPage'
import '@/features/masters/BrandsPage'
import '@/features/masters/SuppliersPage'
import '@/features/masters/SupplierFormPage'
import '@/features/tax/TaxSettingsPage'
import '@/features/products/ProductsPage'
import '@/features/products/ProductFormPage'
import '@/features/stock/StockPage'
import '@/features/stock/StockDetailPage'
import '@/features/stock/OpeningStockPage'
import '@/features/stock/AdjustmentsPage'
import '@/features/approvals/ApprovalsPage'
import '@/features/stock/WastagePage'
import '@/features/stock/ExpiryPage'
import '@/features/stock/ValuationPage'
import '@/features/alerts/AlertsPage'
import '@/features/purchasing/PurchaseOrdersPage'
import '@/features/purchasing/PurchaseOrderPage'
import '@/features/purchasing/ReceiveGoodsPage'
import '@/features/purchasing/GoodsReceiptsPage'
import '@/features/purchasing/GoodsReceiptPage'
import '@/features/purchasing/PurchaseBillsPage'
import '@/features/purchasing/NewPurchaseBillPage'
import '@/features/purchasing/PurchaseBillPage'
import '@/features/purchasing/DebitNotesPage'
import '@/features/purchasing/DebitNotePage'
import '@/features/purchasing/SupplierPaymentsPage'
import '@/features/purchasing/SupplierPaymentPage'
import '@/features/purchasing/PayableAgeingPage'
import '@/features/stock-masters/RawMaterialsPage'
import '@/features/stock-masters/PackingItemsPage'
import '@/features/stock-masters/LabelsPage'
import '@/features/sales/CustomersPage'
import '@/features/sales/CustomerPage'
import '@/features/sales/SalesInvoicesPage'
import '@/features/sales/NewSalesInvoicePage'
import '@/features/sales/SalesInvoicePage'
import '@/features/sales/ReceiptsPage'
import '@/features/sales/ReceiptPage'
import '@/features/sales/ReceivableAgeingPage'
import '@/features/sales/CreditNotesPage'
import '@/features/sales/CreditNotePage'
import '@/features/sales/ChallansPage'
import '@/features/sales/NewChallanPage'
import '@/features/sales/ChallanPage'
import '@/features/sales/TaxSummaryPage'
import '@/features/imports/ImportNewPage'
import '@/features/imports/ImportJobPage'

/** `signedIn: true` starts with a session in memory; `false` lets the silent refresh decide (MSW default: no cookie). */
export function renderApp(path = '/', { signedIn = true }: { signedIn?: boolean } = {}) {
  if (signedIn) startSession(tokenResponse())
  const queryClient = createQueryClient()
  const router = createMemoryRouter(routes, { initialEntries: [path] })
  render(
    <QueryClientProvider client={queryClient}>
      <TooltipProvider>
        <AuthProvider>
          <RouterProvider router={router} />
        </AuthProvider>
        <Toaster />
      </TooltipProvider>
    </QueryClientProvider>,
  )
  return { router, queryClient }
}
