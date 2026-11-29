import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { beforeEach, describe, expect, it } from 'vitest'
import { resetSession } from '@/api/session'
import { me, problem } from '@/test/handlers'
import { setViewport } from '@/test/matchMedia'
import { renderApp } from '@/test/render'
import { server } from '@/test/server'

const FILE_ID = '0b0f6f5e-1f3a-4a57-9a51-3d1f6f6f0501'
const png = (bytes: number) => new File([new Uint8Array(bytes)], 'me.png', { type: 'image/png' })

function serveProfile() {
  const state = { me: { ...me }, patches: [] as unknown[], downloads: [] as (string | null)[] }
  server.use(
    http.get('*/v1/me', () => HttpResponse.json(state.me)),
    http.patch('*/v1/me', async ({ request }) => {
      const body = (await request.json()) as Partial<typeof me>
      state.patches.push(body)
      state.me = { ...state.me, ...body, version: 2 }
      return HttpResponse.json(state.me)
    }),
    http.get('*/v1/files/:fileId', ({ request }) => {
      state.downloads.push(request.headers.get('Authorization'))
      return HttpResponse.arrayBuffer(new Uint8Array([1, 2, 3]).buffer, { headers: { 'Content-Type': 'image/png' } })
    }),
  )
  return state
}

describe('UI-T-013: ProfilePage', () => {
  beforeEach(() => {
    resetSession()
    setViewport(1280)
  })

  it('UI-T-013 / BUG-001: a file over 2 MB says so and is not sent; one of exactly 2 MB is', async () => {
    serveProfile()
    let uploads = 0
    server.use(
      http.post('*/v1/files', () => {
        uploads += 1
        return HttpResponse.json({ id: FILE_ID, purpose: 'avatar', contentType: 'image/png', sizeBytes: 3 }, { status: 201 })
      }),
    )
    renderApp('/profile')
    const input = await screen.findByLabelText('Photo')
    await userEvent.upload(input, png(2 * 1024 * 1024 + 1))
    expect(await screen.findByText('The file is larger than 2 MB.')).toBeInTheDocument()
    expect(screen.queryByRole('img', { name: 'Profile preview' })).not.toBeInTheDocument()
    expect(uploads).toBe(0)

    await userEvent.upload(input, png(2 * 1024 * 1024))
    expect(await screen.findByRole('img', { name: 'Profile preview' })).toBeInTheDocument()
    expect(screen.queryByText('The file is larger than 2 MB.')).not.toBeInTheDocument()
    expect(uploads).toBe(1)
  })

  it('UI-T-013: an upload answered with 413 says it is larger than 2 MB', async () => {
    serveProfile()
    server.use(http.post('*/v1/files', () => problem(413, 'payload-too-large', 'Too large', { maxBytes: 2097152 })))
    renderApp('/profile')
    await userEvent.upload(await screen.findByLabelText('Photo'), png(10))
    expect(await screen.findByText('The file is larger than 2 MB.')).toBeInTheDocument()
    expect(screen.queryByRole('img', { name: 'Profile preview' })).not.toBeInTheDocument()
  })

  it('explains a wrong file type (415)', async () => {
    serveProfile()
    server.use(http.post('*/v1/files', () => problem(415, 'unsupported-media-type', 'Wrong type')))
    renderApp('/profile')
    await userEvent.upload(await screen.findByLabelText('Photo'), png(10))
    expect(await screen.findByText('Use a PNG, JPEG or WebP image.')).toBeInTheDocument()
  })

  it('UI-T-013: after a successful upload the new photo is shown (fetched with the token) and saved with the profile', async () => {
    const state = serveProfile()
    let key: string | null = null
    server.use(
      http.post('*/v1/files', ({ request }) => {
        key = request.headers.get('Idempotency-Key')
        return HttpResponse.json({ id: FILE_ID, purpose: 'avatar', contentType: 'image/png', sizeBytes: 3 }, { status: 201 })
      }),
    )
    renderApp('/profile')
    await userEvent.upload(await screen.findByLabelText('Photo'), png(10))
    const photo = await screen.findByRole('img', { name: 'Profile preview' })
    expect(photo).toHaveAttribute('src', 'data:image/png;base64,AQID')
    expect(state.downloads).toEqual(['Bearer access-token-1'])
    expect(key).toMatch(/^[0-9a-f-]{36}$/)

    await userEvent.click(screen.getByRole('button', { name: 'Save profile' }))
    expect(await screen.findByText('Profile saved.')).toBeInTheDocument()
    expect(state.patches).toEqual([{ version: 1, photoFileId: FILE_ID }])
  })

  it('saves the name; email and mobile are read-only; links lead to password and sessions', async () => {
    const state = serveProfile()
    renderApp('/profile')
    const name = await screen.findByLabelText('Full name')
    expect(screen.getByLabelText('Email')).toHaveAttribute('readonly')
    expect(screen.getByLabelText('Mobile number')).toHaveAccessibleDescription('Ask your administrator to change these.')
    expect(screen.getByRole('link', { name: 'Change password' })).toHaveAttribute('href', '/profile/password')
    expect(screen.getByRole('link', { name: 'Active sessions' })).toHaveAttribute('href', '/profile/sessions')
    await userEvent.clear(name)
    await userEvent.click(screen.getByRole('button', { name: 'Save profile' }))
    expect(await screen.findByText('Enter the full name.')).toBeInTheDocument()
    await userEvent.type(name, 'Asha V')
    await userEvent.click(screen.getByRole('button', { name: 'Save profile' }))
    await waitFor(() => expect(state.patches).toEqual([{ version: 1, fullName: 'Asha V' }]))
  })

  it('shows an error with Retry when the profile cannot be loaded', async () => {
    server.use(http.get('*/v1/me', () => problem(500, 'internal-error', 'Internal error')))
    renderApp('/profile')
    expect(await screen.findByText(/Your profile could not be loaded/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Retry' })).toBeInTheDocument()
  })
})
