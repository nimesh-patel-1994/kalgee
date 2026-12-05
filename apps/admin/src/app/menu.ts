import { Activity, Building2, ChartColumn, CircleUser, CreditCard, FolderTree, LayoutDashboard, Megaphone, PackageMinus, ReceiptText, Settings, ShieldCheck, UserCog, Users, Wallet, type LucideIcon } from 'lucide-react'
import type { Access } from '@/features/access/permissions'

export type MenuGroup = 'Workspace' | 'Platform' | 'Your account'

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
}

// Menu entries are added by the feature that owns the route, with the same rule as the route guard (UI-009).
export const menuItems: MenuItem[] = [
  { group: 'Workspace', to: '/', label: 'Dashboard', icon: LayoutDashboard },
  { group: 'Workspace', to: '/staff', label: 'Staff', icon: Users, access: { module: 'staff', action: 'view' } },
  { group: 'Workspace', to: '/roles', label: 'Roles', icon: ShieldCheck, access: { module: 'roles', action: 'view' } },
  { group: 'Workspace', to: '/settings/subscription', label: 'Subscription', icon: Wallet, access: 'company-admin' },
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
