// UI-061 / TS-024 / SD-113: light or dark as a `dark` class on the root element. The preference is stored only for
// Light or Dark (SEC-UI-007); no stored value means System. No inline script (SEC-UI-004).
import { useSyncExternalStore } from 'react'

export type ThemePreference = 'light' | 'dark' | 'system'
export type Theme = 'light' | 'dark'

const KEY = 'kalgee.theme'
const DARK_DEVICE = '(prefers-color-scheme: dark)'

/** Anything but a known stored choice, also when storage cannot be read, means System. */
function stored(): ThemePreference {
  try {
    const value = window.localStorage.getItem(KEY)
    return value === 'light' || value === 'dark' ? value : 'system'
  } catch {
    return 'system'
  }
}

let preference: ThemePreference = 'system'
const listeners = new Set<() => void>()

const device = () => window.matchMedia?.(DARK_DEVICE)
const resolved = (): Theme => (preference === 'system' ? (device()?.matches ? 'dark' : 'light') : preference)

function apply() {
  document.documentElement.classList.toggle('dark', resolved() === 'dark')
  document.documentElement.dataset.theme = resolved()
  for (const notify of listeners) notify()
}

export function setThemePreference(next: ThemePreference) {
  preference = next
  try {
    if (next === 'system') window.localStorage.removeItem(KEY)
    else window.localStorage.setItem(KEY, next)
  } catch {
    // Storage is blocked: the choice holds for this visit.
  }
  apply()
}

/** Applies the stored choice and follows the device and other tabs. Returns what stops the listening. */
export function initTheme() {
  preference = stored()
  apply()
  const query = device()
  const onStorage = (event: StorageEvent) => {
    // A null key: the other tab cleared the whole storage.
    if (event.key !== KEY && event.key !== null) return
    preference = stored()
    apply()
  }
  query?.addEventListener('change', apply)
  window.addEventListener('storage', onStorage)
  return () => {
    query?.removeEventListener('change', apply)
    window.removeEventListener('storage', onStorage)
  }
}

function subscribe(notify: () => void) {
  listeners.add(notify)
  return () => void listeners.delete(notify)
}

export const useThemePreference = () => useSyncExternalStore(subscribe, () => preference)
export const useTheme = () => useSyncExternalStore(subscribe, resolved)
