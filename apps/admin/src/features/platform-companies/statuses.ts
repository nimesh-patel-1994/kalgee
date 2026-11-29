// DES-041: one mapping of company status words and badge colours.
export const COMPANY_STATUSES = {
  trial: { label: 'Trial', variant: 'outline' },
  active: { label: 'Active', variant: 'default' },
  expired: { label: 'Expired', variant: 'secondary' },
  suspended: { label: 'Suspended', variant: 'destructive' },
} as const
