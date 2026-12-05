// UI-009: the one rule behind the menu, the route guards and hidden controls. Decided from `getMyPermissions`,
// never from role names (UI-REV-008). UX only: the API authorises every request (SEC-UI-003).
import { useMyPermissionsQuery, type MyPermissions } from './api'
import type { Action } from './grants'

export type Access = { module: string; action: Action } | 'super-admin' | 'company-admin' | 'company-setup'

export function isAllowed(mine: MyPermissions, access: Access) {
  // Platform pages: the Super Admin, and not while acting as a company.
  if (access === 'super-admin') return mine.roleKind === 'super_admin' && !mine.impersonating
  // The company's own billing (UI-025). The API admits no 'login as' token there.
  if (access === 'company-admin') return mine.roleKind === 'company_admin' && !mine.impersonating
  // The company's setup (UI-033, UI-034): its Admin, or the Super Admin while acting as the company (TS-012 step 9).
  if (access === 'company-setup') return mine.roleKind === 'company_admin' || Boolean(mine.impersonating)
  return mine.permissions.some((p) => p.module === access.module && p.actions.includes(access.action))
}

/** False until the permissions are loaded, so a control is never shown by mistake. */
export function usePermission(module: string, action: Action) {
  const { data } = useMyPermissionsQuery()
  return data ? isAllowed(data, { module, action }) : false
}
