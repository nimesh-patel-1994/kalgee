import { Building2, CircleUser, CreditCard, LayoutDashboard, ReceiptText, ShieldCheck, UserCog, Users, type LucideIcon } from 'lucide-react'
import type { Access } from '@/features/access/permissions'

export interface MenuItem {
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
  { to: '/', label: 'Dashboard', icon: LayoutDashboard },
  { to: '/staff', label: 'Staff', icon: Users, access: { module: 'staff', action: 'view' } },
  { to: '/roles', label: 'Roles', icon: ShieldCheck, access: { module: 'roles', action: 'view' } },
  { to: '/platform/companies', label: 'Companies', icon: Building2, access: 'super-admin' },
  { to: '/platform/plans', label: 'Plans', icon: CreditCard, access: 'super-admin' },
  { to: '/platform/billing', label: 'Billing', icon: ReceiptText, access: 'super-admin' },
  { to: '/platform/admin-roles', label: 'Company Admin roles', icon: UserCog, access: 'super-admin' },
  { to: '/profile', label: 'Profile', icon: CircleUser, ownAccount: true },
]
