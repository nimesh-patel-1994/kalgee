import type { ReactNode } from 'react'
import { createBrowserRouter, type RouteObject } from 'react-router'
import type { Action } from '@/features/access/grants'
import { AuthLayout } from '@/features/auth/AuthLayout'
import RouteError from '@/features/shell/RouteError'
import ForbiddenPage from '@/features/shell/ForbiddenPage'
import NotFoundPage from '@/features/shell/NotFoundPage'
import { AppShell } from './AppShell'
import { CompanyAdminRoute, CompanySetupRoute, ImportRoute, OwnAccountRoute, PermissionRoute, ProtectedRoute, SuperAdminRoute } from './guards'
import {
  AdminRoleFormPage,
  ActivityPage,
  AdminRolesPage,
  AnnouncementsPage,
  CategoriesPage,
  CompanySubscriptionPage,
  OffboardingPage,
  PlatformDashboardPage,
  PlatformSettingsPage,
  BillingPage,
  ChangePasswordPage,
  CompaniesPage,
  CompanyDetailPage,
  CompanyFormPage,
  CompanySettingsPage,
  MasterConfigurationPage,
  UnitsPage,
  BrandsPage,
  CompanyCategoriesPage,
  SupplierFormPage,
  SuppliersPage,
  TaxSettingsPage,
  ProductFormPage,
  ProductsPage,
  StockPage,
  StockDetailPage,
  OpeningStockPage,
  AdjustmentsPage,
  WastagePage,
  ExpiryPage,
  ValuationPage,
  AlertsPage, PurchaseOrderPage, PurchaseOrdersPage, ReceiveGoodsPage, GoodsReceiptsPage, GoodsReceiptPage, PurchaseBillsPage, NewPurchaseBillPage, PurchaseBillPage,
  DebitNotesPage, DebitNotePage, SupplierPaymentsPage, SupplierPaymentPage, PayableAgeingPage,
  SalesInvoicesPage, NewSalesInvoicePage, SalesInvoicePage, CustomersPage, CustomerPage,
  RawMaterialsPage,
  PackingItemsPage,
  LabelsPage,
  ApprovalsPage,
  ImportJobPage,
  ImportNewPage,
  DashboardPage,
  ForgotPasswordPage,
  LoginPage,
  PlanFormPage,
  PlansPage,
  ProfilePage,
  ResetPasswordPage,
  RoleFormPage,
  RolesPage,
  SessionsPage,
  StaffFormPage,
  StaffListPage,
} from './lazy-pages'

const permitted = (path: string, module: string, action: Action, page: ReactNode): RouteObject => ({
  path,
  element: <PermissionRoute access={{ module, action }}>{page}</PermissionRoute>,
})
const ownAccount = (path: string, page: ReactNode): RouteObject => ({ path, element: <OwnAccountRoute>{page}</OwnAccountRoute> })
const companySetup = (path: string, page: ReactNode): RouteObject => ({ path, element: <CompanySetupRoute>{page}</CompanySetupRoute> })
const platform = (path: string, page: ReactNode): RouteObject => ({ path, element: <SuperAdminRoute>{page}</SuperAdminRoute> })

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
      {
        // Inside the shell, so a failing page keeps the menu and the 'login as' banner (UI-REV-015).
        errorElement: <RouteError />,
        children: [
          { index: true, element: <DashboardPage /> },
          ownAccount('profile', <ProfilePage />),
          ownAccount('profile/password', <ChangePasswordPage />),
          ownAccount('profile/sessions', <SessionsPage />),
          permitted('staff', 'staff', 'view', <StaffListPage />),
          permitted('staff/new', 'staff', 'create', <StaffFormPage />),
          permitted('staff/:userId', 'staff', 'view', <StaffFormPage />),
          permitted('roles', 'roles', 'view', <RolesPage />),
          permitted('roles/new', 'roles', 'create', <RoleFormPage />),
          permitted('roles/:roleId', 'roles', 'view', <RoleFormPage />),
          platform('platform/companies', <CompaniesPage />),
          platform('platform/companies/new', <CompanyFormPage />),
          platform('platform/companies/:companyId', <CompanyDetailPage />),
          platform('platform/companies/:companyId/edit', <CompanyFormPage />),
          platform('platform/plans', <PlansPage />),
          platform('platform/plans/new', <PlanFormPage />),
          platform('platform/plans/:planId', <PlanFormPage />),
          platform('platform/billing', <BillingPage />),
          platform('platform/admin-roles', <AdminRolesPage />),
          platform('platform/admin-roles/new', <AdminRoleFormPage />),
          platform('platform/admin-roles/:roleId', <AdminRoleFormPage />),
          platform('platform/dashboard', <PlatformDashboardPage />),
          platform('platform/announcements', <AnnouncementsPage />),
          platform('platform/categories', <CategoriesPage />),
          platform('platform/settings', <PlatformSettingsPage />),
          platform('platform/activity', <ActivityPage />),
          platform('platform/offboarding', <OffboardingPage />),
          { path: 'settings/subscription', element: <CompanyAdminRoute><CompanySubscriptionPage /></CompanyAdminRoute> },
          companySetup('settings/company', <CompanySettingsPage />),
          companySetup('settings/master-configuration', <MasterConfigurationPage />),
          permitted('settings/tax', 'tax', 'view', <TaxSettingsPage />),
          permitted('masters/categories', 'categories', 'view', <CompanyCategoriesPage />),
          permitted('masters/brands', 'brands', 'view', <BrandsPage />),
          permitted('masters/units', 'units', 'view', <UnitsPage />),
          permitted('masters/suppliers', 'suppliers', 'view', <SuppliersPage />),
          permitted('masters/suppliers/new', 'suppliers', 'create', <SupplierFormPage />),
          permitted('masters/suppliers/:supplierId', 'suppliers', 'view', <SupplierFormPage />),
          permitted('products', 'products', 'view', <ProductsPage />),
          permitted('products/new', 'products', 'create', <ProductFormPage />),
          permitted('products/:productId', 'products', 'view', <ProductFormPage />),
          permitted('stock', 'stock', 'view', <StockPage />),
          permitted('stock/opening', 'stock', 'create', <OpeningStockPage />),
          permitted('stock/adjustments', 'stock', 'view', <AdjustmentsPage />),
          permitted('stock/wastage', 'stock', 'view', <WastagePage />),
          permitted('stock/expiry', 'stock', 'view', <ExpiryPage />),
          permitted('stock/valuation', 'stock', 'view', <ValuationPage />),
          permitted('stock/:stockItemId', 'stock', 'view', <StockDetailPage />),
          permitted('purchasing/orders', 'purchase_orders', 'view', <PurchaseOrdersPage />),
          permitted('purchasing/orders/new', 'purchase_orders', 'create', <PurchaseOrderPage />),
          permitted('purchasing/orders/:purchaseOrderId', 'purchase_orders', 'view', <PurchaseOrderPage />),
          permitted('purchasing/orders/:purchaseOrderId/receive', 'goods_receipts', 'create', <ReceiveGoodsPage />),
          permitted('purchasing/receipts', 'goods_receipts', 'view', <GoodsReceiptsPage />),
          permitted('purchasing/receipts/:goodsReceiptId', 'goods_receipts', 'view', <GoodsReceiptPage />),
          permitted('purchasing/bills', 'purchase_bills', 'view', <PurchaseBillsPage />),
          permitted('purchasing/bills/new', 'purchase_bills', 'create', <NewPurchaseBillPage />),
          permitted('purchasing/bills/:purchaseBillId', 'purchase_bills', 'view', <PurchaseBillPage />),
          permitted('purchasing/returns', 'purchase_returns', 'view', <DebitNotesPage />),
          permitted('purchasing/returns/:debitNoteId', 'purchase_returns', 'view', <DebitNotePage />),
          permitted('purchasing/payments', 'supplier_payments', 'view', <SupplierPaymentsPage />),
          permitted('purchasing/payments/:supplierPaymentId', 'supplier_payments', 'view', <SupplierPaymentPage />),
          permitted('purchasing/ageing', 'supplier_payments', 'view', <PayableAgeingPage />),
          permitted('sales/invoices', 'sales_invoices', 'view', <SalesInvoicesPage />),
          permitted('sales/invoices/new', 'sales_invoices', 'create', <NewSalesInvoicePage />),
          permitted('sales/invoices/:salesInvoiceId', 'sales_invoices', 'view', <SalesInvoicePage />),
          permitted('sales/customers', 'customers', 'view', <CustomersPage />),
          permitted('sales/customers/new', 'customers', 'create', <CustomerPage />),
          permitted('sales/customers/:customerId', 'customers', 'view', <CustomerPage />),
          companySetup('approvals', <ApprovalsPage />),
          permitted('alerts', 'alerts', 'view', <AlertsPage />),
          permitted('raw-materials', 'raw_materials', 'view', <RawMaterialsPage />),
          permitted('packing-items', 'packing_items', 'view', <PackingItemsPage />),
          permitted('labels', 'labels', 'view', <LabelsPage />),
          { path: 'imports/new', element: <ImportRoute><ImportNewPage /></ImportRoute> },
          // The job names its entity, so the server decides who may read it.
          { path: 'imports/:jobId', element: <ImportJobPage /> },
          { path: '403', element: <ForbiddenPage /> },
          { path: '*', element: <NotFoundPage /> },
        ],
      },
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
