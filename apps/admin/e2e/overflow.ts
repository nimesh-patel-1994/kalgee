import type { Page } from '@playwright/test'

/** True when nothing is wider than the window. */
export const noPageOverflow = (page: Page) =>
  page.evaluate(() => {
    // The app clips sideways overflow (Hallmark gate 34): lift the clip to see whether something is too wide.
    const roots = [document.documentElement, document.body]
    for (const root of roots) root.style.overflowX = 'visible'
    const fits = document.documentElement.scrollWidth <= window.innerWidth
    for (const root of roots) root.style.overflowX = ''
    return fits
  })
