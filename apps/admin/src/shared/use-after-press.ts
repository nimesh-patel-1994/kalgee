// UI-062: a message that appears when a field is left moves what is below it. The press that left the field would then
// end beside its target and the click would be lost, so a message waits until the mouse button (or tap) is released.
import { useState, useSyncExternalStore } from 'react'

let pressed = false
const waiting = new Set<() => void>()

function release() {
  // After the `click` that follows `mouseup` in the same task.
  setTimeout(() => {
    pressed = false
    for (const notify of waiting) notify()
  })
}

// `mousedown`, not `pointerdown`: it comes before the focus moves, also for a tap.
document.addEventListener('mousedown', () => (pressed = true), true)
for (const type of ['mouseup', 'dragend', 'contextmenu']) document.addEventListener(type, release, true)
window.addEventListener('blur', release)

function subscribe(notify: () => void) {
  waiting.add(notify)
  return () => void waiting.delete(notify)
}

/** `value`, except that a change made while the mouse button is down shows once it is released. */
export function useAfterPress<T>(value: T): T {
  const held = useSyncExternalStore(subscribe, () => pressed)
  const [shown, setShown] = useState(value)
  if (!held && shown !== value) setShown(value)
  return held ? shown : value
}
