// The one en-IN formatter module (ui-scope section 3, "Copy").
const dateTime = new Intl.DateTimeFormat('en-IN', { dateStyle: 'medium', timeStyle: 'short' })

/** A server date-time (UTC, ISO 8601) in the user's time zone, e.g. "15 Nov 2026, 2:30 pm". */
export const formatDateTime = (iso: string) => dateTime.format(new Date(iso))
