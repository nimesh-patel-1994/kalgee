// UI-027: the words for announcements.
import type { Announcement } from './api'

export const KINDS: Record<Announcement['kind'], string> = { announcement: 'Announcement', maintenance: 'Maintenance' }

export function stateOf({ startsAt, endsAt }: Pick<Announcement, 'startsAt' | 'endsAt'>, now = Date.now()) {
  if (endsAt && Date.parse(endsAt) <= now) return 'Ended'
  return Date.parse(startsAt) > now ? 'Scheduled' : 'Running'
}
