// UI-049, UI-052: the days of a log, 30 up to today by default.
import { useState } from 'react'
import { addDays, todayIn } from '@/shared/lib/format'

const DEFAULT_DAYS = 30

export function useDateRange() {
  const today = todayIn(Intl.DateTimeFormat().resolvedOptions().timeZone)
  const [from, setFrom] = useState(() => addDays(today, -DEFAULT_DAYS + 1))
  const [to, setTo] = useState(today)
  return { from, to, setFrom, setTo }
}
