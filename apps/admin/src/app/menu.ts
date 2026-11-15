import { LayoutDashboard, type LucideIcon } from 'lucide-react'

export interface MenuItem {
  to: string
  label: string
  icon: LucideIcon
}

// Menu entries are added by the feature that owns the route; permission filtering arrives with UI-009.
export const menuItems: MenuItem[] = [{ to: '/', label: 'Dashboard', icon: LayoutDashboard }]
