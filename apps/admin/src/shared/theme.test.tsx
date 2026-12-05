// UI-T-062 and UI-T-063: the theme preference and its switch (UI-061, SEC-UI-007).
import { act, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { resetSession } from '@/api/session'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { initTheme, setThemePreference } from './theme'

const KEY = 'kalgee.theme'
const isDark = () => document.documentElement.classList.contains('dark')

/** A device whose colour scheme can be changed; also answers the width queries. */
function device(dark: boolean) {
  setViewport(1280)
  const widths = window.matchMedia
  const listeners = new Set<() => void>()
  const query = {
    matches: dark,
    addEventListener: (_: string, listener: () => void) => void listeners.add(listener),
    removeEventListener: (_: string, listener: () => void) => void listeners.delete(listener),
  }
  window.matchMedia = ((text: string) => (text.includes('prefers-color-scheme') ? query : widths(text))) as typeof window.matchMedia
  return (next: boolean) =>
    act(() => {
      query.matches = next
      for (const listener of listeners) listener()
    })
}

let stop = () => {}
/** What a page load does (main.tsx). */
function load() {
  stop()
  stop = initTheme()
}

beforeEach(() => {
  resetSession()
  localStorage.clear()
})
afterEach(() => {
  vi.restoreAllMocks()
  setThemePreference('system')
  stop()
  localStorage.clear()
  document.documentElement.classList.remove('dark')
})

describe('ThemeStore (UI-T-062)', () => {
  it('UI-T-062: no choice on a dark device is dark and stores nothing', () => {
    device(true)
    load()
    expect(isDark()).toBe(true)
    expect(localStorage.length).toBe(0)
  })

  it('UI-T-062: Light stays light after a reload; System removes the key and follows the device again', () => {
    const change = device(true)
    load()
    setThemePreference('light')
    expect(localStorage.getItem(KEY)).toBe('light')
    load()
    expect(isDark()).toBe(false)
    change(false)
    change(true)
    expect(isDark()).toBe(false)

    setThemePreference('system')
    expect(localStorage.getItem(KEY)).toBeNull()
    expect(isDark()).toBe(true)
    change(false)
    expect(isDark()).toBe(false)
  })

  it('UI-T-062: a broken stored value follows the device', () => {
    localStorage.setItem(KEY, 'purple')
    const change = device(false)
    load()
    expect(isDark()).toBe(false)
    change(true)
    expect(isDark()).toBe(true)
  })

  it('UI-T-062: blocked storage still switches for the visit', () => {
    for (const method of ['getItem', 'setItem', 'removeItem'] as const) {
      vi.spyOn(Storage.prototype, method).mockImplementation(() => {
        throw new DOMException('blocked', 'SecurityError')
      })
    }
    device(false)
    load()
    setThemePreference('dark')
    expect(isDark()).toBe(true)
    setThemePreference('system')
    expect(isDark()).toBe(false)
  })

  it('UI-T-062: a choice made in another tab applies here', () => {
    device(false)
    load()
    localStorage.setItem(KEY, 'dark')
    window.dispatchEvent(new StorageEvent('storage', { key: KEY, newValue: 'dark' }))
    expect(isDark()).toBe(true)
    localStorage.removeItem(KEY)
    window.dispatchEvent(new StorageEvent('storage', { key: KEY, newValue: null }))
    expect(isDark()).toBe(false)
  })
})

describe('ThemeSwitch (UI-T-063)', () => {
  for (const [screenName, path, signedIn, heading] of [
    ['AppShell', '/', true, 'Dashboard'],
    ['Login', '/login', false, 'Sign in'],
  ] as const) {
    it(`UI-T-063: ${screenName}: by keyboard, three choices with the current one marked, and the theme changes`, async () => {
      device(false)
      load()
      renderApp(path, { signedIn })
      await screen.findByRole('heading', { name: heading })

      const trigger = screen.getByRole('button', { name: 'Theme' })
      trigger.focus()
      await userEvent.keyboard('{Enter}')
      const choices = await screen.findAllByRole('menuitemradio')
      expect(choices.map((choice) => choice.textContent)).toEqual(['Light', 'Dark', 'System'])
      expect(screen.getByRole('menuitemradio', { name: 'System' })).toBeChecked()

      await userEvent.keyboard('{ArrowDown}')
      await waitFor(() => expect(screen.getByRole('menuitemradio', { name: 'Dark' })).toHaveFocus())
      await userEvent.keyboard('{Enter}')
      expect(isDark()).toBe(true)
      expect(localStorage.getItem(KEY)).toBe('dark')

      await waitFor(() => expect(trigger).toHaveFocus())
      await userEvent.keyboard('{Enter}')
      expect(await screen.findByRole('menuitemradio', { name: 'Dark' })).toBeChecked()
    })
  }
})
