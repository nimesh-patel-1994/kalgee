// UI-023 / REQ-009: shown while the company is `expired` (the grace period: users still sign in).
export function ExpiryBanner() {
  return (
    <div role="status" className="mb-4 rounded-md border border-warning bg-warning-muted px-3 py-2 text-sm font-medium text-warning">
      Your company's subscription has expired. Renew it now: access is suspended when the grace period ends. Contact the platform
      administrator to renew.
    </div>
  )
}
