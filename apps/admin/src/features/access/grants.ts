// A grant is one "module:action" pair, the form the API uses to list refused permissions.
import type { components } from '@/api/schema'

export type Action = components['schemas']['Action']
type ModulePermission = components['schemas']['ModulePermission']

export const ACTIONS: Action[] = ['view', 'create', 'edit', 'delete', 'export']

export const grantKey = (module: string, action: Action) => `${module}:${action}`

export const toGrants = (permissions: ModulePermission[]) =>
  new Set(permissions.flatMap(({ module, actions }) => actions.map((action) => grantKey(module, action))))

export function fromGrants(grants: Iterable<string>): ModulePermission[] {
  const byModule = new Map<string, Action[]>()
  for (const grant of grants) {
    const [module, action] = grant.split(':') as [string, Action]
    byModule.set(module, [...(byModule.get(module) ?? []), action])
  }
  return [...byModule].map(([module, actions]) => ({ module, actions: ACTIONS.filter((a) => actions.includes(a)) }))
}
