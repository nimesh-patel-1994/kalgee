// UI-033: the tabs that save into the company settings record: bank, invoices, alerts, stock rules and session.
import { useId, useState } from 'react'
import { Controller, useFieldArray } from 'react-hook-form'
import { Link } from 'react-router'
import { useSession } from '@/features/auth/api'
import { SecretField } from '@/shared/secret-field'
import { Button } from '@/shared/ui/button'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Label } from '@/shared/ui/label'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'
import { Switch } from '@/shared/ui/switch'
import { Textarea } from '@/shared/ui/textarea'
import { useSaveCompanySettingsMutation, type CompanySettings, type CompanySettingsUpdate } from './api'
import { alertSchema, bankSchema, invoiceSchema, MAX_ALERT_STEPS, rmcSchema, sessionSchema, type AlertValues, type BankValues, type InvoiceValues, type RmcValues, type SessionValues } from './schemas'
import { SectionShell } from './SectionShell'
import { formatMoney } from '@/shared/lib/format'
import { useSectionForm } from './use-section-form'

export interface SettingsTabProps {
  settings: CompanySettings
  refetch: () => Promise<CompanySettings | undefined>
}

const bankValues = ({ bank }: CompanySettings): BankValues => ({
  bankName: bank.bankName ?? '',
  branch: bank.branch ?? '',
  ifsc: bank.ifsc ?? '',
  accountHolder: bank.accountHolder ?? '',
  bankAccountNumber: '',
})

const bankBody = ({ bankAccountNumber, ...values }: BankValues) => ({
  bankName: values.bankName || null,
  branch: values.branch || null,
  ifsc: values.ifsc || null,
  accountHolder: values.accountHolder || null,
  bankAccountNumber: bankAccountNumber || undefined,
})

export function BankTab({ settings, refetch }: SettingsTabProps) {
  const [replacing, setReplacing] = useState(false)
  const section = useSectionForm<CompanySettings, BankValues, CompanySettingsUpdate>({
    record: settings,
    schema: bankSchema,
    toValues: bankValues,
    toBody: bankBody,
    mutation: useSaveCompanySettingsMutation(),
    refetch,
    saved: 'Bank details saved.',
    secrets: ['bankAccountNumber'],
    onSaved: () => setReplacing(false),
  })
  const { form, pending } = section
  const { errors, isDirty } = form.formState
  const text = (name: keyof BankValues) => ({ ...form.register(name), disabled: pending })

  return (
    <SectionShell label="Bank details" section={section} dirty={isDirty}>
      <div className="grid items-start gap-4 lg:grid-cols-2">
        <FormField label="Bank name" error={errors.bankName?.message}>
          {(control) => <Input {...control} {...text('bankName')} maxLength={100} autoComplete="off" />}
        </FormField>
        <FormField label="Branch" error={errors.branch?.message}>
          {(control) => <Input {...control} {...text('branch')} maxLength={100} autoComplete="off" />}
        </FormField>
        <FormField label="IFSC" hint="11 characters, for example ABCD0123456." error={errors.ifsc?.message}>
          {(control) => <Input {...control} {...text('ifsc')} maxLength={11} autoCapitalize="characters" autoComplete="off" />}
        </FormField>
        <FormField label="Account holder" error={errors.accountHolder?.message}>
          {(control) => <Input {...control} {...text('accountHolder')} maxLength={120} autoComplete="off" />}
        </FormField>
      </div>
      <SecretField
        label="Account number"
        saved={settings.bank.accountNumber}
        replacing={replacing}
        onReplace={() => {
          setReplacing(true)
          // After the field has appeared.
          requestAnimationFrame(() => form.setFocus('bankAccountNumber'))
        }}
        onKeep={() => {
          form.resetField('bankAccountNumber')
          setReplacing(false)
        }}
        disabled={pending}
        error={errors.bankAccountNumber?.message}
        field={form.register('bankAccountNumber')}
        maxLength={18}
        numeric
      />
    </SectionShell>
  )
}

const invoiceValues = (settings: CompanySettings): InvoiceValues => ({
  invoicePrefix: settings.invoicePrefix,
  invoiceTemplate: settings.invoiceTemplate,
  fssaiLicenceNumber: settings.fssaiLicenceNumber ?? '',
  invoiceTerms: settings.invoiceTerms ?? '',
  upiId: settings.upiId ?? '',
  printBankOnInvoice: settings.printBankOnInvoice,
})

const invoiceBody = (values: InvoiceValues) => ({
  ...values,
  fssaiLicenceNumber: values.fssaiLicenceNumber || null,
  invoiceTerms: values.invoiceTerms || null,
  upiId: values.upiId || null,
})

export function InvoicesTab({ settings, refetch }: SettingsTabProps) {
  const section = useSectionForm<CompanySettings, InvoiceValues, CompanySettingsUpdate>({
    record: settings,
    schema: invoiceSchema,
    toValues: invoiceValues,
    toBody: invoiceBody,
    mutation: useSaveCompanySettingsMutation(),
    refetch,
    saved: 'Invoice settings saved.',
  })
  const { form, pending } = section
  const { errors, isDirty } = form.formState
  const bankSwitch = useId()

  return (
    <SectionShell label="Invoice settings" section={section} dirty={isDirty}>
      <div className="grid items-start gap-4 lg:grid-cols-2">
        <FormField label="Invoice prefix" required hint="1 to 5 capital letters or digits." error={errors.invoicePrefix?.message}>
          {(control) => <Input {...control} {...form.register('invoicePrefix')} maxLength={5} autoCapitalize="characters" autoComplete="off" disabled={pending} />}
        </FormField>
        <FormField label="Next number preview" hint="Updated when you save.">
          {(control) => <Input {...control} readOnly value={settings.invoiceNumberExample} />}
        </FormField>
        <Controller
          control={form.control}
          name="invoiceTemplate"
          render={({ field }) => (
            <FormField label="Invoice template" required error={errors.invoiceTemplate?.message}>
              {(control) => (
                <Select value={field.value} onValueChange={field.onChange} disabled={pending}>
                  <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="standard">Standard (A4)</SelectItem>
                    <SelectItem value="thermal">Thermal (80 mm receipt)</SelectItem>
                  </SelectContent>
                </Select>
              )}
            </FormField>
          )}
        />
        <FormField label="FSSAI licence number" hint="Optional. 14 digits." error={errors.fssaiLicenceNumber?.message}>
          {(control) => <Input {...control} {...form.register('fssaiLicenceNumber')} inputMode="numeric" maxLength={14} autoComplete="off" disabled={pending} />}
        </FormField>
        <FormField label="UPI ID for payment QR" hint="Optional. Empty: invoices have no payment QR." error={errors.upiId?.message}>
          {(control) => <Input {...control} {...form.register('upiId')} maxLength={320} autoCapitalize="none" autoComplete="off" spellCheck={false} disabled={pending} />}
        </FormField>
      </div>
      <FormField label="Invoice terms" hint="Printed on every invoice. Up to 1,000 characters." error={errors.invoiceTerms?.message}>
        {(control) => <Textarea {...control} {...form.register('invoiceTerms')} rows={4} maxLength={1000} disabled={pending} />}
      </FormField>
      <Controller
        control={form.control}
        name="printBankOnInvoice"
        render={({ field }) => (
          <div className="flex items-center gap-3">
            <Switch id={bankSwitch} ref={field.ref} checked={field.value} onCheckedChange={field.onChange} onBlur={field.onBlur} disabled={pending} />
            <Label htmlFor={bankSwitch}>Print bank details on invoices</Label>
          </div>
        )}
      />
    </SectionShell>
  )
}

const alertValues = (settings: CompanySettings): AlertValues => ({
  expiryAlertDays: settings.expiryAlertDays.map((days) => ({ days: String(days) })),
  approvalValue: String(settings.approvalValue),
  poApprovalValue: settings.poApprovalValue == null ? '' : String(settings.poApprovalValue),
})

const alertBody = (values: AlertValues) => ({
  // The server keeps the longest notice first.
  expiryAlertDays: values.expiryAlertDays.map(({ days }) => Number(days)).sort((a, b) => b - a),
  approvalValue: Number(values.approvalValue),
  poApprovalValue: values.poApprovalValue === '' ? null : Number(values.poApprovalValue),
})

export function AlertsTab({ settings, refetch }: SettingsTabProps) {
  const impersonating = Boolean(useSession().impersonation)
  const section = useSectionForm<CompanySettings, AlertValues, CompanySettingsUpdate>({
    record: settings,
    schema: alertSchema,
    toValues: alertValues,
    toBody: alertBody,
    mutation: useSaveCompanySettingsMutation(),
    refetch,
    saved: 'Alert settings saved.',
  })
  const { form, pending } = section
  const { errors, isDirty } = form.formState
  const rows = useFieldArray({ control: form.control, name: 'expiryAlertDays' })
  // A message about the whole list (from the server, or the minimum).
  const listError = errors.expiryAlertDays?.message ?? errors.expiryAlertDays?.root?.message

  return (
    <SectionShell label="Alert settings" section={section} dirty={isDirty}>
      <fieldset className="grid gap-3">
        <legend className="mb-1 font-medium">Expiry alerts</legend>
        <p className="text-muted-foreground">Days before a batch expires on which you are told. Up to {MAX_ALERT_STEPS}.</p>
        {listError && <FormError>{listError}</FormError>}
        {rows.fields.map((row, index) => (
          <div key={row.id} className="flex items-start gap-3">
            <FormField className="w-40" label={`Alert ${index + 1} (days before)`} required error={errors.expiryAlertDays?.[index]?.days?.message}>
              {(control) => <Input {...control} {...form.register(`expiryAlertDays.${index}.days`)} inputMode="numeric" maxLength={3} disabled={pending} />}
            </FormField>
            <Button type="button" variant="outline" className="mt-6" aria-label={`Remove alert ${index + 1}`} disabled={pending || rows.fields.length === 1} onClick={() => rows.remove(index)}>
              Remove
            </Button>
          </div>
        ))}
        <Button type="button" variant="outline" className="justify-self-start" disabled={pending || rows.fields.length >= MAX_ALERT_STEPS} onClick={() => rows.append({ days: '' })}>
          Add alert
        </Button>
      </fieldset>
      <FormField className="max-w-xs" label="Approval value (₹)" required hint="A stock adjustment above this value needs approval." error={errors.approvalValue?.message}>
        {(control) => <Input {...control} {...form.register('approvalValue')} inputMode="decimal" maxLength={11} disabled={pending} />}
      </FormField>
      <FormField
        className="max-w-xs"
        label="Purchase order approval value (₹)"
        hint={`Empty: the approval value above (${formatMoney(settings.approvalValue)}) is used.`}
        error={errors.poApprovalValue?.message}
      >
        {(control) => <Input {...control} {...form.register('poApprovalValue')} inputMode="decimal" maxLength={11} disabled={pending} />}
      </FormField>
      {/* OQ-36: notification preferences are each person's own email switches. The profile is closed during 'login as'. */}
      {!impersonating && (
        <p>
          <Link to="/profile" className="rounded-sm text-primary underline underline-offset-4 focus-visible:ring-3 focus-visible:ring-ring/50 focus-visible:outline-none">
            Your own email notification settings
          </Link>
        </p>
      )}
    </SectionShell>
  )
}

const RMC_BASES: [CompanySettings['rmcPriceBasis'], string][] = [
  ['average', 'Average price'],
  ['latest', 'Latest price'],
  ['batch_actual', 'Actual price of the batch'],
]

const rmcValues = (settings: CompanySettings): RmcValues => ({ rmcPriceBasis: settings.rmcPriceBasis })

function RmcForm({ settings, refetch }: SettingsTabProps) {
  const section = useSectionForm<CompanySettings, RmcValues, CompanySettingsUpdate>({
    record: settings,
    schema: rmcSchema,
    toValues: rmcValues,
    toBody: (values) => values,
    mutation: useSaveCompanySettingsMutation(),
    refetch,
    saved: 'Price basis saved.',
  })
  const { form, pending } = section

  return (
    <SectionShell label="Price basis" section={section} dirty={form.formState.isDirty}>
      <Controller
        control={form.control}
        name="rmcPriceBasis"
        render={({ field }) => (
          <FormField className="max-w-xs" label="Raw material cost basis" required hint="Used from Phase 4.">
            {(control) => (
              <Select value={field.value} onValueChange={field.onChange} disabled={pending}>
                <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {RMC_BASES.map(([value, label]) => (
                    <SelectItem key={value} value={value}>
                      {label}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            )}
          </FormField>
        )}
      />
    </SectionShell>
  )
}

export function StockRulesTab(props: SettingsTabProps) {
  const { stockRules } = props.settings
  const rules = [
    {
      name: 'First expiry, first out (FEFO)',
      value: stockRules.fefo ? 'Always on' : 'Off',
      reason: 'Stock that expires first is used first, so that less of it is wasted.',
    },
    {
      name: 'No negative stock',
      value: stockRules.negativeStockAllowed ? 'Off' : 'Always on',
      reason: 'More than is in stock can never be issued or sold, so the stock figures stay true.',
    },
  ]
  return (
    <div className="space-y-8">
      <section aria-label="Fixed stock rules" className="max-w-3xl space-y-3">
        <p className="text-muted-foreground">These rules are the same for every company and cannot be changed.</p>
        <dl className="divide-y rounded-md border">
          {rules.map((rule) => (
            <div key={rule.name} className="space-y-1 p-3">
              <dt className="font-medium">{rule.name}</dt>
              <dd>{rule.value}</dd>
              <dd className="text-muted-foreground">{rule.reason}</dd>
            </div>
          ))}
        </dl>
      </section>
      <RmcForm {...props} />
    </div>
  )
}

const sessionValues = (settings: CompanySettings): SessionValues => ({ idleTimeoutMinutes: settings.idleTimeoutMinutes?.toString() ?? '' })

const sessionBody = (values: SessionValues) => ({ idleTimeoutMinutes: values.idleTimeoutMinutes ? Number(values.idleTimeoutMinutes) : null })

export function SessionTab({ settings, refetch }: SettingsTabProps) {
  const section = useSectionForm<CompanySettings, SessionValues, CompanySettingsUpdate>({
    record: settings,
    schema: sessionSchema,
    toValues: sessionValues,
    toBody: sessionBody,
    mutation: useSaveCompanySettingsMutation(),
    refetch,
    saved: 'Session settings saved.',
  })
  const { form, pending } = section
  const { errors, isDirty } = form.formState

  return (
    <SectionShell label="Session settings" section={section} dirty={isDirty}>
      <FormField
        className="max-w-xs"
        label="Sign out after inactivity (minutes)"
        hint={`5 to 240. Empty uses the platform default. In force now: ${settings.effectiveIdleTimeoutMinutes} minutes.`}
        error={errors.idleTimeoutMinutes?.message}
      >
        {(control) => <Input {...control} {...form.register('idleTimeoutMinutes')} inputMode="numeric" maxLength={3} disabled={pending} />}
      </FormField>
    </SectionShell>
  )
}
