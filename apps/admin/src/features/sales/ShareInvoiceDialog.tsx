// UI-078: share the invoice by a secure link, WhatsApp, SMS or email, and revoke links. A link holds its token only
// in this dialog's state: it is never cached, stored or put into the app's address (SEC-UI-011).
import { useRef, useState } from 'react'
import { toast } from 'sonner'
import { z } from 'zod'
import type { AppProblem } from '@/api/problem'
import { useIdempotencyKey } from '@/api/idempotency'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import { ConfirmButton } from '@/shared/confirm-button'
import { formatDateTime } from '@/shared/lib/format'
import { ErrorWithRetry, LoadingRows } from '@/shared/states'
import { Badge } from '@/shared/ui/badge'
import { Button } from '@/shared/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/shared/ui/dialog'
import { FormError, FormField, FormNotice } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/shared/ui/tabs'
import { Textarea } from '@/shared/ui/textarea'
import type { SalesInvoice } from './api'
import { MOBILE_MESSAGE, MOBILE } from './customer-values'
import { useCreateShareLinkMutation, useEmailInvoiceMutation, useRevokeShareLinkMutation, useShareLinksQuery, type ShareChannel, type ShareLink, type ShareLinkCreated } from './documents-api'

const CHANNEL_LABEL: Record<ShareLink['channel'], string> = { link: 'Link', whatsapp: 'WhatsApp', sms: 'SMS', email: 'Email' }
const isPhone = () => /Android|iPhone|iPad|iPod/i.test(navigator.userAgent)

async function copy(text: string, done: string) {
  try {
    await navigator.clipboard.writeText(text)
    toast.success(done)
  } catch {
    toast.error('Could not copy. Select the text and copy it yourself.')
  }
}

/** Makes one link; the result lives only here until the values change or the dialog closes. */
function useNewLink(salesInvoiceId: string) {
  const create = useCreateShareLinkMutation(salesInvoiceId)
  const { keyFor, renew } = useIdempotencyKey()
  const [link, setLink] = useState<ShareLinkCreated>()
  const [problem, setProblem] = useState<AppProblem>()

  const make = async (channel: ShareChannel, extra: { mobile?: string; expiresInDays?: number }) => {
    const body = { channel, expiresInDays: 30, ...extra }
    setProblem(undefined)
    try {
      setLink(await create.mutateAsync({ body, idempotencyKey: keyFor(body) }))
      renew()
    } catch (error) {
      setProblem(problemOf(error))
    } finally {
      create.reset()
    }
  }
  const clear = () => {
    setLink(undefined)
    setProblem(undefined)
  }
  return { link, problem, pending: create.isPending, make, clear }
}

function Message({ text }: { text: string }) {
  return <FormField label="Message">{(control) => <Textarea {...control} value={text} readOnly rows={4} />}</FormField>
}

function LinkTab({ salesInvoiceId }: { salesInvoiceId: string }) {
  const [days, setDays] = useState('30')
  const { link, problem, pending, make, clear } = useNewLink(salesInvoiceId)
  return (
    <div className="grid gap-3">
      {problem && <FormError>{writeMessage(problem)}</FormError>}
      <FormField label="Link expires after">
        {(control) => (
          <Select
            value={days}
            disabled={pending}
            onValueChange={(next) => {
              setDays(next)
              clear()
            }}
          >
            <SelectTrigger {...control} className="w-full">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="1">1 day</SelectItem>
              <SelectItem value="7">7 days</SelectItem>
              <SelectItem value="30">30 days</SelectItem>
            </SelectContent>
          </Select>
        )}
      </FormField>
      {link ? (
        <>
          <FormNotice>Link created. Copy it now: it is not shown again.</FormNotice>
          <FormField label="Share link">{(control) => <Input {...control} value={link.url} readOnly onFocus={(event) => event.target.select()} />}</FormField>
          <Button type="button" className="justify-self-start" onClick={() => void copy(link.url, 'Link copied.')}>
            Copy link
          </Button>
        </>
      ) : (
        <Button type="button" className="justify-self-start" disabled={pending} onClick={() => void make('link', { expiresInDays: Number(days) })}>
          {pending ? 'Creating…' : 'Create link'}
        </Button>
      )}
    </div>
  )
}

/** WhatsApp and SMS: the message is prepared first, so that opening the app is its own press and is not blocked. */
function MobileTab({ invoice, channel }: { invoice: SalesInvoice; channel: 'whatsapp' | 'sms' }) {
  // The buyer's saved number, without its country code.
  const [mobile, setMobile] = useState(() => (invoice.buyer.mobile ?? '').replace(/^\+91/, ''))
  const [invalid, setInvalid] = useState(false)
  const { link, problem, pending, make, clear } = useNewLink(invoice.id)
  const phone = isPhone()

  const prepare = (event: React.FormEvent) => {
    event.preventDefault()
    const value = mobile.trim()
    if (value && !MOBILE.test(value)) return setInvalid(true)
    void make(channel, { mobile: value || undefined })
  }

  return (
    <form noValidate aria-label={`Share by ${CHANNEL_LABEL[channel]}`} onSubmit={prepare} className="grid gap-3">
      {problem && !problem.fieldErrors.mobile && <FormError>{writeMessage(problem)}</FormError>}
      <FormField
        label="Mobile number"
        hint="Empty: the buyer's saved number, if there is one."
        error={invalid ? MOBILE_MESSAGE : problem?.fieldErrors.mobile?.join(' ')}
      >
        {(control) => (
          <Input
            {...control}
            type="tel"
            inputMode="tel"
            autoComplete="off"
            value={mobile}
            disabled={pending}
            onChange={(event) => {
              setMobile(event.target.value)
              setInvalid(false)
              clear()
            }}
          />
        )}
      </FormField>
      {!link && (
        <Button type="submit" className="justify-self-start" disabled={pending}>
          {pending ? 'Preparing…' : 'Prepare message'}
        </Button>
      )}
      {link && (
        <>
          <Message text={link.message} />
          {channel === 'sms' && !phone && <FormNotice>Open this on a phone or copy the message.</FormNotice>}
          <div className="flex flex-wrap gap-2">
            {channel === 'whatsapp' && link.whatsappUrl && (
              <Button type="button" onClick={() => window.open(link.whatsappUrl!, '_blank', 'noopener')}>
                Open WhatsApp
              </Button>
            )}
            {channel === 'sms' && phone && link.smsUri && (
              <Button asChild>
                <a href={link.smsUri} rel="noopener">
                  Open SMS
                </a>
              </Button>
            )}
            <Button type="button" variant="outline" onClick={() => void copy(link.message, 'Message copied.')}>
              Copy message
            </Button>
          </div>
        </>
      )}
    </form>
  )
}

const email = z.email().max(254)

function EmailTab({ invoice, onUseLink }: { invoice: SalesInvoice; onUseLink: () => void }) {
  const send = useEmailInvoiceMutation(invoice.id)
  const { keyFor, renew } = useIdempotencyKey()
  const [to, setTo] = useState(invoice.buyer.email ?? '')
  const [invalid, setInvalid] = useState(false)
  const result = send.data
  const problem = send.error ? problemOf(send.error) : undefined

  const onSubmit = (event: React.FormEvent) => {
    event.preventDefault()
    const address = to.trim()
    if (!email.safeParse(address).success) return setInvalid(true)
    const body = { to: address, expiresInDays: 30 }
    send.mutate({ body, idempotencyKey: keyFor(body) }, { onSuccess: renew })
  }

  return (
    <form noValidate aria-label="Share by email" onSubmit={onSubmit} className="grid gap-3">
      {problem && !problem.fieldErrors.to && <FormError>{problem.code === 'email-limit-reached' ? 'Daily email limit reached. Copy a link instead.' : writeMessage(problem)}</FormError>}
      {result?.sent === true && <FormNotice>Email sent.</FormNotice>}
      {result?.sent === false && (
        <>
          <FormError>The email could not be sent; copy the link instead.</FormError>
          {/* The email answer carries no address to copy: the Link tab makes one. */}
          <Button type="button" variant="outline" className="justify-self-start" onClick={onUseLink}>
            Get a link to copy
          </Button>
        </>
      )}
      <FormField label="To" required error={invalid ? 'Enter a valid email address.' : problem?.fieldErrors.to?.join(' ')}>
        {(control) => (
          <Input
            {...control}
            type="email"
            autoComplete="off"
            maxLength={254}
            value={to}
            disabled={send.isPending}
            onChange={(event) => {
              setTo(event.target.value)
              setInvalid(false)
              send.reset()
            }}
          />
        )}
      </FormField>
      <Button type="submit" className="justify-self-start" disabled={send.isPending}>
        {send.isPending ? 'Sending…' : 'Send email'}
      </Button>
    </form>
  )
}

const linkState = (link: ShareLink) => (link.revokedAt ? 'Revoked' : new Date(link.expiresAt) <= new Date() ? 'Expired' : 'Active')

function SharedLinks({ salesInvoiceId }: { salesInvoiceId: string }) {
  const links = useShareLinksQuery(salesInvoiceId)
  const revoke = useRevokeShareLinkMutation(salesInvoiceId)
  const heading = useRef<HTMLHeadingElement>(null)

  return (
    <section aria-labelledby="shared-links" className="grid gap-2 border-t pt-3">
      <h3 id="shared-links" ref={heading} tabIndex={-1} className="rounded-sm font-medium outline-none focus-visible:ring-3 focus-visible:ring-ring/50">
        Shared links
      </h3>
      {links.isError && <ErrorWithRetry message={`The shared links could not be loaded. ${writeMessage(problemOf(links.error))}`} onRetry={() => void links.refetch()} />}
      {links.isPending && <LoadingRows label="Loading shared links" />}
      {links.data?.length === 0 && <p className="text-muted-foreground">No links yet.</p>}
      {!!links.data?.length && (
        <ul className="grid gap-2">
          {links.data.map((link) => {
            const state = linkState(link)
            const name = `${CHANNEL_LABEL[link.channel]} link created ${formatDateTime(link.createdAt)}`
            return (
              <li key={link.id} aria-label={name} className="grid gap-1 rounded-lg border p-3">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <span className="font-medium break-all">
                    {CHANNEL_LABEL[link.channel]}
                    {link.recipient && ` to ${link.recipient}`}
                  </span>
                  <Badge variant={state === 'Active' ? 'default' : 'secondary'}>{state}</Badge>
                </div>
                <p className="text-muted-foreground">
                  Created {formatDateTime(link.createdAt)}. Expires {formatDateTime(link.expiresAt)}. Opened {link.openCount} {link.openCount === 1 ? 'time' : 'times'}.
                </p>
                {state === 'Active' && (
                  <div>
                    <ConfirmButton
                      label="Revoke"
                      accessibleLabel={`Revoke the ${name}`}
                      title="Revoke this link?"
                      description="Whoever has the link can no longer open the invoice."
                      confirmLabel="Revoke link"
                      destructive
                      disabled={revoke.isPending}
                      focusAfterClose={heading}
                      onConfirm={() =>
                        revoke.mutate(link.id, {
                          onSuccess: () => toast.success('Link revoked.'),
                          onError: (error) => toast.error(`The link was not revoked. ${writeMessage(problemOf(error))}`),
                        })
                      }
                    />
                  </div>
                )}
              </li>
            )
          })}
        </ul>
      )}
    </section>
  )
}

const TABS = [
  ['link', 'Link'],
  ['whatsapp', 'WhatsApp'],
  ['sms', 'SMS'],
  ['email', 'Email'],
] as const

export function ShareInvoiceDialog({ invoice, onClose, onCloseAutoFocus }: { invoice: SalesInvoice; onClose: () => void; onCloseAutoFocus: (event: Event) => void }) {
  const [tab, setTab] = useState('link')
  const linkTab = useRef<HTMLButtonElement>(null)
  // The pressed button goes away with its tab: the focus moves to the Link tab.
  const showLinkTab = () => {
    setTab('link')
    linkTab.current?.focus()
  }

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90vh] grid-cols-1 overflow-y-auto sm:max-w-lg" onCloseAutoFocus={onCloseAutoFocus}>
        <DialogHeader>
          <DialogTitle>Share invoice {invoice.number}</DialogTitle>
          <DialogDescription>Anyone with the link can open this invoice until it expires or you revoke it.</DialogDescription>
        </DialogHeader>
        <Tabs value={tab} onValueChange={setTab} className="gap-3">
          <TabsList className="w-full">
            {TABS.map(([value, label]) => (
              <TabsTrigger key={value} value={value} ref={value === 'link' ? linkTab : undefined}>
                {label}
              </TabsTrigger>
            ))}
          </TabsList>
          <TabsContent value="link">
            <LinkTab salesInvoiceId={invoice.id} />
          </TabsContent>
          <TabsContent value="whatsapp">
            <MobileTab invoice={invoice} channel="whatsapp" />
          </TabsContent>
          <TabsContent value="sms">
            <MobileTab invoice={invoice} channel="sms" />
          </TabsContent>
          <TabsContent value="email">
            <EmailTab invoice={invoice} onUseLink={showLinkTab} />
          </TabsContent>
        </Tabs>
        <SharedLinks salesInvoiceId={invoice.id} />
      </DialogContent>
    </Dialog>
  )
}
