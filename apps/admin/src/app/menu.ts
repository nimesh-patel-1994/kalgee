import { Activity, Archive, Banknote, Hourglass, Undo2, ArrowUpDown, Bell, Boxes, CalendarClock, IndianRupee, Sticker, Trash2, Wheat, ClipboardCheck, Contact, FileText, Building2, ChartColumn, CircleUser, CreditCard, FolderTree, LayoutDashboard, Megaphone, Package, PackageMinus, Percent, ReceiptText, Ruler, PackageCheck, ShoppingCart, Settings, Shapes, SlidersHorizontal, Store, ShieldCheck, Tag, Truck, UserCog, Users, Wallet, type LucideIcon } from 'lucide-react'
import type { ComponentType } from 'react'
import type { Access } from '@/features/access/permissions'
import { PendingBadge } from '@/features/approvals/PendingBadge'

export type MenuGroup = 'Workspace' | 'Stock' | 'Purchasing' | 'Sales' | 'Masters' | 'Team' | 'Settings' | 'Platform' | 'Your account'

export interface MenuItem {
  /** The heading the entry sits under; entries of a group follow each other. */
  group: MenuGroup
  to: string
  label: string
  icon: LucideIcon
  /** Shown only when the user has it; entries without it are shown to everyone signed in. */
  access?: Access
  /** The signed-in person's own account: hidden while acting as a company (UI-018). */
  ownAccount?: boolean
  /** Shown after the label, e.g. a count (UI-048). */
  badge?: ComponentType
}

// Menu entries are added by the feature that owns the route, with the same rule as the route guard (UI-009).
export const menuItems: MenuItem[] = [
  { group: 'Workspace', to: '/', label: 'Dashboard', icon: LayoutDashboard },
  { group: 'Workspace', to: '/products', label: 'Products', icon: Package, access: { module: 'products', action: 'view' } },
  { group: 'Stock', to: '/stock', label: 'Stock on hand', icon: Boxes, access: { module: 'stock', action: 'view' } },
  { group: 'Stock', to: '/stock/adjustments', label: 'Adjustments', icon: ArrowUpDown, access: { module: 'stock', action: 'view' } },
  { group: 'Stock', to: '/stock/wastage', label: 'Wastage', icon: Trash2, access: { module: 'stock', action: 'view' } },
  { group: 'Stock', to: '/stock/expiry', label: 'Expiry', icon: CalendarClock, access: { module: 'stock', action: 'view' } },
  { group: 'Stock', to: '/stock/valuation', label: 'Valuation', icon: IndianRupee, access: { module: 'stock', action: 'view' } },
  { group: 'Stock', to: '/approvals', label: 'Approvals', icon: ClipboardCheck, access: 'company-setup', badge: PendingBadge },
  { group: 'Stock', to: '/alerts', label: 'Alerts', icon: Bell, access: { module: 'alerts', action: 'view' } },
  { group: 'Stock', to: '/raw-materials', label: 'Raw materials', icon: Wheat, access: { module: 'raw_materials', action: 'view' } },
  { group: 'Stock', to: '/packing-items', label: 'Packing', icon: Archive, access: { module: 'packing_items', action: 'view' } },
  { group: 'Stock', to: '/labels', label: 'Labels', icon: Sticker, access: { module: 'labels', action: 'view' } },
  { group: 'Purchasing', to: '/purchasing/orders', label: 'Purchase orders', icon: ShoppingCart, access: { module: 'purchase_orders', action: 'view' } },
  { group: 'Purchasing', to: '/purchasing/receipts', label: 'Goods receipts', icon: PackageCheck, access: { module: 'goods_receipts', action: 'view' } },
  { group: 'Purchasing', to: '/purchasing/bills', label: 'Purchase bills', icon: ReceiptText, access: { module: 'purchase_bills', action: 'view' } },
  { group: 'Purchasing', to: '/purchasing/returns', label: 'Purchase returns', icon: Undo2, access: { module: 'purchase_returns', action: 'view' } },
  { group: 'Purchasing', to: '/purchasing/payments', label: 'Supplier payments', icon: Banknote, access: { module: 'supplier_payments', action: 'view' } },
  { group: 'Purchasing', to: '/purchasing/ageing', label: 'Payable ageing', icon: Hourglass, access: { module: 'supplier_payments', action: 'view' } },
  { group: 'Sales', to: '/sales/invoices', label: 'Sales invoices', icon: FileText, access: { module: 'sales_invoices', action: 'view' } },
  { group: 'Sales', to: '/sales/customers', label: 'Customers', icon: Contact, access: { module: 'customers', action: 'view' } },
  { group: 'Sales', to: '/sales/receipts', label: 'Customer payments', icon: Banknote, access: { module: 'customer_receipts', action: 'view' } },
  { group: 'Sales', to: '/sales/ageing', label: 'Receivable ageing', icon: Hourglass, access: { module: 'customer_receipts', action: 'view' } },
  { group: 'Sales', to: '/sales/credit-notes', label: 'Credit notes', icon: Undo2, access: { module: 'sales_returns', action: 'view' } },
  { group: 'Sales', to: '/sales/challans', label: 'Delivery challans', icon: Truck, access: { module: 'delivery_challans', action: 'view' } },
  { group: 'Sales', to: '/sales/tax-summary', label: 'Sales tax summary', icon: Percent, access: { module: 'sales_invoices', action: 'view' } },
  { group: 'Masters', to: '/masters/categories', label: 'Categories', icon: Shapes, access: { module: 'categories', action: 'view' } },
  { group: 'Masters', to: '/masters/brands', label: 'Brands', icon: Tag, access: { module: 'brands', action: 'view' } },
  { group: 'Masters', to: '/masters/units', label: 'Units', icon: Ruler, access: { module: 'units', action: 'view' } },
  { group: 'Masters', to: '/masters/suppliers', label: 'Suppliers', icon: Truck, access: { module: 'suppliers', action: 'view' } },
  { group: 'Team', to: '/staff', label: 'Staff', icon: Users, access: { module: 'staff', action: 'view' } },
  { group: 'Team', to: '/roles', label: 'Roles', icon: ShieldCheck, access: { module: 'roles', action: 'view' } },
  { group: 'Settings', to: '/settings/company', label: 'Company', icon: Store, access: 'company-setup' },
  { group: 'Settings', to: '/settings/master-configuration', label: 'Master Configuration', icon: SlidersHorizontal, access: 'company-setup' },
  { group: 'Settings', to: '/settings/subscription', label: 'Subscription', icon: Wallet, access: 'company-admin' },
  { group: 'Settings', to: '/settings/tax', label: 'Tax', icon: Percent, access: { module: 'tax', action: 'view' } },
  { group: 'Platform', to: '/platform/dashboard', label: 'Platform dashboard', icon: ChartColumn, access: 'super-admin' },
  { group: 'Platform', to: '/platform/companies', label: 'Companies', icon: Building2, access: 'super-admin' },
  { group: 'Platform', to: '/platform/plans', label: 'Plans', icon: CreditCard, access: 'super-admin' },
  { group: 'Platform', to: '/platform/billing', label: 'Billing', icon: ReceiptText, access: 'super-admin' },
  { group: 'Platform', to: '/platform/categories', label: 'Global categories', icon: FolderTree, access: 'super-admin' },
  { group: 'Platform', to: '/platform/announcements', label: 'Announcements', icon: Megaphone, access: 'super-admin' },
  { group: 'Platform', to: '/platform/admin-roles', label: 'Company Admin roles', icon: UserCog, access: 'super-admin' },
  { group: 'Platform', to: '/platform/activity', label: 'Activity log', icon: Activity, access: 'super-admin' },
  { group: 'Platform', to: '/platform/offboarding', label: 'Offboarding', icon: PackageMinus, access: 'super-admin' },
  { group: 'Platform', to: '/platform/settings', label: 'Settings', icon: Settings, access: 'super-admin' },
  { group: 'Your account', to: '/profile', label: 'Profile', icon: CircleUser, ownAccount: true },
]
