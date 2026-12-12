// Hands bytes that were fetched with the bearer token to the browser as a download.
export function saveFile(content: ArrayBuffer, type: string, filename: string) {
  const url = URL.createObjectURL(new Blob([content], { type }))
  const link = document.createElement('a')
  link.href = url
  link.download = filename
  link.click()
  // Later, so the browser has taken the file.
  setTimeout(() => URL.revokeObjectURL(url), 60_000)
}

/** Also shows the file in a new tab. A browser may block that; the download has happened by then. */
export function openInNewTab(content: ArrayBuffer, type: string) {
  const url = URL.createObjectURL(new Blob([content], { type }))
  window.open(url, '_blank', 'noopener')
  // Later, so the new tab has read it.
  setTimeout(() => URL.revokeObjectURL(url), 60_000)
}

/** The file name the server chose (`Content-Disposition`), or the fallback. */
export function serverFileName(response: Response, fallback: string) {
  return /filename="?([^";]+)"?/i.exec(response.headers.get('Content-Disposition') ?? '')?.[1]?.trim() || fallback
}

export const invoiceFileName = (number: string) => `${number.replaceAll('/', '-')}.pdf`
