// Server identifiers as readable words (History panel and activity log).
/** `fullName` becomes "Full name", `status-change` "Status change". */
export function words(text: string) {
  const spaced = text.replace(/([a-z0-9])([A-Z])/g, '$1 $2').replace(/[-_]/g, ' ').toLowerCase()
  return spaced.charAt(0).toUpperCase() + spaced.slice(1)
}
