// UI-008 / TS-002: the browser-side inactivity timer (UX only; the server enforces the idle timeout too).
import { useEffect, useRef } from 'react'

const ACTIVITY_EVENTS = ['pointerdown', 'keydown', 'scroll', 'focus'] as const
const CHANNEL = 'kalgee-activity' // carries only a timestamp, so every tab of this browser shares one idle clock
const THROTTLE_MS = 1000

/** Calls `onTimeout` once after `timeoutMinutes` without pointer, key, scroll or focus activity in any tab. */
export function useInactivityTimer(timeoutMinutes: number, onTimeout: () => void) {
  const onTimeoutRef = useRef(onTimeout)
  useEffect(() => {
    onTimeoutRef.current = onTimeout
  })

  useEffect(() => {
    const limit = timeoutMinutes * 60_000
    let last = Date.now()
    let timer: ReturnType<typeof setTimeout> | undefined
    let expired = false
    const channel = typeof BroadcastChannel === 'undefined' ? null : new BroadcastChannel(CHANNEL)

    const expire = () => {
      if (expired) return
      expired = true
      onTimeoutRef.current()
    }
    const arm = () => {
      clearTimeout(timer)
      timer = setTimeout(() => (Date.now() - last >= limit ? expire() : arm()), Math.max(0, limit - (Date.now() - last)))
    }
    const onActivity = () => {
      const now = Date.now()
      // A sleeping laptop may not have run the timer: the first action after the limit signs out instead of resetting.
      if (now - last >= limit) return expire()
      if (now - last < THROTTLE_MS) return
      last = now
      arm()
      channel?.postMessage(now)
    }
    const onMessage = (event: MessageEvent) => {
      if (typeof event.data !== 'number' || event.data <= last) return
      last = Math.min(event.data, Date.now())
      arm()
    }

    ACTIVITY_EVENTS.forEach((name) => window.addEventListener(name, onActivity, { capture: true, passive: true }))
    channel?.addEventListener('message', onMessage)
    arm()
    return () => {
      clearTimeout(timer)
      ACTIVITY_EVENTS.forEach((name) => window.removeEventListener(name, onActivity, { capture: true }))
      channel?.close()
    }
  }, [timeoutMinutes])
}
