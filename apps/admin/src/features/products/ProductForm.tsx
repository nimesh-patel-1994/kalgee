// UI-045: add, edit or view one product: basics, prices, tax, the compliance fields of its category and images.
import { zodResolver } from '@hookform/resolvers/zod'
import { useEffect, useId, useState } from 'react'
import { Controller, useForm, useWatch, type Path } from 'react-hook-form'
import { Link, useNavigate } from 'react-router'
import { toast } from 'sonner'
import { applyFieldErrors, type AppProblem } from '@/api/problem'
import type { components } from '@/api/schema'
import { useMyPermissionsQuery } from '@/features/access/api'
import { writeMessage } from '@/features/access/messages'
import { useCreateSubmit } from '@/features/access/use-create-submit'
import { isAllowed, usePermission } from '@/features/access/permissions'
import { problemOf } from '@/features/auth/messages'
import { useTaxRatesQuery } from '@/features/tax/api'
import { splitOf } from '@/features/tax/tax-values'
import { ConfirmButton } from '@/shared/confirm-button'
import { SaveProblem } from '@/shared/save-problem'
import { Button } from '@/shared/ui/button'
import { FormError, FormField, FormNotice } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { Label } from '@/shared/ui/label'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/shared/ui/select'
import { Switch } from '@/shared/ui/switch'
import { Textarea } from '@/shared/ui/textarea'
import { UnsavedGuard } from '@/shared/unsaved-guard'
import { useRefusedFocus } from '@/shared/use-refused-focus'
import {
  useCreateProductMutation,
  useDeleteProductMutation,
  useSetProductImagesMutation,
  useUpdateProductMutation,
  type Product,
  type ProductDefaults,
} from './api'
import { ComplianceSection } from './ComplianceSection'
import { ProductImages } from './ProductImages'
import { TaxSection } from './TaxSection'
import { categoryLabel, productSchema, toBody, toValues, type CategoryChoice, type ComplianceField, type ProductValues } from './values'

type Profile = components['schemas']['ComplianceProfile']
// Only what the choices show, so a read-only view can build them from the product itself.
type UnitChoice = Pick<components['schemas']['Unit'], 'id' | 'code'> & { name?: string }
type BrandChoice = Pick<components['schemas']['Brand'], 'id' | 'name'>

const LIST = '/products'
const NONE = 'none'
const INDIA_GST = 'IN-GST'

/** Server refusals that belong to one field. */
const REFUSED: Record<string, [Path<ProductValues>, string]> = {
  'sku-taken': ['sku', 'Another product already has this SKU.'],
  'barcode-taken': ['barcode', 'Another product already has this barcode.'],
  'price-above-mrp': ['sellingPrice', 'Selling price cannot be above MRP.'],
  'unit-locked': ['unitId', 'The unit cannot change once stock has moved.'],
}

const inOrder = (product: Product | undefined) => [...(product?.images ?? [])].sort((a, b) => a.sortOrder - b.sortOrder).map((image) => image.fileId)
const sameIds = (a: string[], b: string[]) => a.length === b.length && a.every((id, index) => id === b[index])

export function ProductForm({
  product,
  readOnly = false,
  canDelete = false,
  defaults,
  categories,
  profiles,
  units,
  brands,
  refetch,
}: {
  /** Left out for a new one. */
  product?: Product
  readOnly?: boolean
  canDelete?: boolean
  defaults: ProductDefaults
  categories: CategoryChoice[]
  profiles: Profile[]
  units: UnitChoice[]
  /** Undefined while they load. */
  brands: BrandChoice[] | undefined
  /** The latest record, for a reload after a version conflict. */
  refetch?: () => Promise<Product | undefined>
}) {
  const navigate = useNavigate()
  const activeId = useId()
  const websiteId = useId()
  const create = useCreateProductMutation()
  const update = useUpdateProductMutation()
  const remove = useDeleteProductMutation()
  const setImages = useSetProductImagesMutation()
  const submit = useCreateSubmit(create.mutate)
  const mine = useMyPermissionsQuery()
  const canRates = usePermission('tax', 'view')
  const rates = useTaxRatesQuery(INDIA_GST, canRates)
  /** The record the form was built from; the version is taken from it. */
  const [stored, setStored] = useState(product)
  const initialImages = inOrder(stored)
  const [imageIds, setImageIds] = useState(initialImages)
  const [leaveTo, setLeaveTo] = useState<string>()
  const [inUse, setInUse] = useState(false)

  const categoryOf = (id: string) => categories.find((category) => category.id === id)
  const fieldsOf = (id: string): ComplianceField[] => profiles.find((profile) => profile.code === categoryOf(id)?.profileCode)?.fields ?? []

  const everyField = profiles.flatMap((profile) => profile.fields)

  const form = useForm<ProductValues>({
    // The compliance fields change with the category, so the schema reads them when it validates.
    resolver: (values, context, options) => zodResolver(productSchema(() => fieldsOf(values.categoryId)))(values, context, options),
    mode: 'onTouched',
    defaultValues: toValues(stored, { configured: defaults.taxDefaultsConfigured }, everyField),
  })
  const { errors, isDirty } = form.formState
  const categoryId = useWatch({ control: form.control, name: 'categoryId' })
  const category = categoryOf(categoryId)
  const fields = fieldsOf(categoryId)
  const pending = create.isPending || update.isPending || setImages.isPending
  const disabled = pending || Boolean(leaveTo) || readOnly
  const setRefused = useRefusedFocus(form.setFocus, pending)
  const failure = (create.error ?? update.error) ? problemOf(create.error ?? update.error) : undefined
  const imagesChanged = !sameIds(imageIds, initialImages)
  const required = !readOnly
  const canSetLicence = mine.data ? isAllowed(mine.data, 'company-setup') : false

  // Leaves once the guard knows that nothing is unsaved any more (its effect runs before this one).
  useEffect(() => {
    if (leaveTo) void navigate(leaveTo)
  }, [leaveTo, navigate])

  const onSubmit = form.handleSubmit((values) => {
    if (!category) return
    setRefused(undefined)
    setInUse(false)
    const entry = rates.data?.items.find((item) => String(item.ratePercent) === values.rate)
    const body = toBody(values, category, fieldsOf(values.categoryId), entry && splitOf(entry))
    const refused = (problem: AppProblem) => {
      const field = REFUSED[problem.code]
      if (field) form.setError(field[0], { type: 'server', message: field[1] })
      else applyFieldErrors(form, problem)
      setRefused(field?.[0] ?? (Object.keys(problem.fieldErrors)[0] as Path<ProductValues> | undefined))
    }
    /** The images are stored with the version the product has just been given. */
    const done = async (saved: Product) => {
      const message = stored ? 'Product saved.' : 'Product added.'
      if (!imagesChanged) {
        toast.success(message)
        return setLeaveTo(LIST)
      }
      try {
        await setImages.mutateAsync({ productId: saved.id, fileIds: imageIds, version: saved.version })
        toast.success(message)
        setLeaveTo(LIST)
      } catch (cause) {
        // The product exists now, so the form moves to it and the images can be tried again there.
        toast.error(`${message} The images were not saved: ${writeMessage(problemOf(cause))}`)
        setLeaveTo(`/products/${saved.id}`)
      }
    }
    if (stored) update.mutate({ productId: stored.id, body: { ...body, version: stored.version } }, { onSuccess: (saved) => void done(saved), onError: (cause) => refused(problemOf(cause)) })
    else submit(body, (saved) => void done(saved), refused)
  })

  const reload = async () => {
    const latest = await refetch?.()
    if (!latest) return
    setStored(latest)
    form.reset(toValues(latest, { configured: defaults.taxDefaultsConfigured }, everyField))
    setImageIds(inOrder(latest))
    update.reset()
  }

  const text = (name: Path<ProductValues>) => ({ ...form.register(name), disabled })
  const price = (name: 'mrp' | 'sellingPrice' | 'costPrice' | 'wholesalePrice', label: string, requiredField: boolean) => (
    <FormField label={label} required={requiredField && required} hint={name === 'sellingPrice' ? 'Not above the MRP.' : undefined} error={errors[name]?.message}>
      {(control) => <Input {...control} {...text(name)} inputMode="decimal" maxLength={11} autoComplete="off" />}
    </FormField>
  )

  return (
    <form noValidate aria-label="Product" onSubmit={(event) => void onSubmit(event)} aria-busy={pending} className="grid max-w-4xl gap-8">
      {readOnly && <FormNotice>You can see this product but not change it.</FormNotice>}
      {failure && !REFUSED[failure.code] && <SaveProblem problem={failure} onReload={() => void reload()} />}
      {inUse && (
        <FormError className="flex flex-wrap items-center justify-between gap-3">
          <span>This product has stock movements, labels or rate changes, so it cannot be deleted.</span>
          <Button
            type="button"
            variant="outline"
            disabled={disabled}
            onClick={() => {
              form.setValue('active', false, { shouldDirty: true })
              void onSubmit()
            }}
          >
            Deactivate instead
          </Button>
        </FormError>
      )}

      <section aria-labelledby="product-basics" className="grid gap-4">
        <h2 id="product-basics" className="text-lg font-semibold">
          Basics
        </h2>
        <div className="grid items-start gap-4 lg:grid-cols-2">
          <FormField label="Name" required={required} error={errors.name?.message} className="lg:col-span-2">
            {(control) => <Input {...control} {...text('name')} maxLength={200} autoComplete="off" />}
          </FormField>
          <FormField label="SKU" required={required} error={errors.sku?.message}>
            {(control) => <Input {...control} {...text('sku')} maxLength={40} autoComplete="off" />}
          </FormField>
          <FormField label="Barcode" hint="8, 12, 13 or 14 digits need a valid check digit." error={errors.barcode?.message}>
            {(control) => <Input {...control} {...text('barcode')} maxLength={48} autoComplete="off" />}
          </FormField>
          <Controller
            control={form.control}
            name="categoryId"
            render={({ field }) => (
              <FormField label="Category" required={required} hint={category ? `Compliance profile: ${profiles.find((p) => p.code === category.profileCode)?.name ?? category.profileCode}` : undefined} error={errors.categoryId?.message}>
                {(control) => (
                  <Select value={field.value} onValueChange={field.onChange} disabled={disabled}>
                    <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                      <SelectValue placeholder="Choose a category" />
                    </SelectTrigger>
                    <SelectContent>
                      {categories.map((entry) => (
                        <SelectItem key={entry.id} value={entry.id}>
                          {categoryLabel(entry)}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                )}
              </FormField>
            )}
          />
          <Controller
            control={form.control}
            name="brandId"
            render={({ field }) => (
              <FormField label="Brand">
                {(control) => (
                  // A select whose value has no item yet would empty itself, so it waits for the list.
                  <Select key={brands ? 'ready' : 'loading'} value={field.value || NONE} onValueChange={(value) => field.onChange(value === NONE ? '' : value)} disabled={disabled || !brands}>
                    <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                      <SelectValue />
                    </SelectTrigger>
                    <SelectContent>
                      <SelectItem value={NONE}>No brand</SelectItem>
                      {(brands ?? []).map((brand) => (
                        <SelectItem key={brand.id} value={brand.id}>
                          {brand.name}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                )}
              </FormField>
            )}
          />
          <Controller
            control={form.control}
            name="unitId"
            render={({ field }) => (
              <FormField
                label="Unit"
                required={required}
                hint={stored?.unitLocked ? 'The unit cannot change once stock has moved.' : undefined}
                error={errors.unitId?.message}
              >
                {(control) => (
                  <Select value={field.value} onValueChange={field.onChange} disabled={disabled || Boolean(stored?.unitLocked)}>
                    <SelectTrigger {...control} ref={field.ref} onBlur={field.onBlur} className="w-full">
                      <SelectValue placeholder="Choose a unit" />
                    </SelectTrigger>
                    <SelectContent>
                      {units.map((unit) => (
                        <SelectItem key={unit.id} value={unit.id}>
                          {unit.name ? `${unit.code} (${unit.name})` : unit.code}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                )}
              </FormField>
            )}
          />
          <FormField label="Description" error={errors.description?.message} className="lg:col-span-2">
            {(control) => <Textarea {...control} {...text('description')} rows={3} maxLength={4000} />}
          </FormField>
        </div>
        <div className="flex flex-wrap gap-x-8 gap-y-3">
          <Controller
            control={form.control}
            name="visibleOnWebsite"
            render={({ field }) => (
              <div className="flex items-center gap-3">
                <Switch id={websiteId} ref={field.ref} checked={field.value} onCheckedChange={field.onChange} onBlur={field.onBlur} disabled={disabled} />
                <Label htmlFor={websiteId}>Visible on website</Label>
              </div>
            )}
          />
          <Controller
            control={form.control}
            name="active"
            render={({ field }) => (
              <div className="flex items-center gap-3">
                <Switch id={activeId} ref={field.ref} checked={field.value} onCheckedChange={field.onChange} onBlur={field.onBlur} disabled={disabled} />
                <Label htmlFor={activeId}>Active</Label>
              </div>
            )}
          />
        </div>
      </section>

      <section aria-labelledby="product-prices" className="grid gap-4">
        <h2 id="product-prices" className="text-lg font-semibold">
          Prices (₹)
        </h2>
        <div className="grid items-start gap-4 sm:grid-cols-2 lg:grid-cols-4">
          {price('mrp', 'MRP', true)}
          {price('sellingPrice', 'Selling price', true)}
          {price('costPrice', 'Cost price', false)}
          {price('wholesalePrice', 'Wholesale price', false)}
        </div>
      </section>

      <TaxSection
        control={form.control}
        register={form.register}
        errors={errors}
        defaults={defaults}
        rates={rates.data?.items}
        ratesNote={!canRates ? 'The tax rates are shown to users who may see tax settings.' : rates.isError ? 'The tax rates could not be loaded. Reload the page.' : undefined}
        disabled={disabled}
        required={required}
      />

      <ComplianceSection
        profileCode={category?.profileCode}
        fields={fields}
        control={form.control}
        register={form.register}
        errors={errors}
        disabled={disabled}
        fssaiMissing={!defaults.fssaiLicenceConfigured}
        canSetLicence={canSetLicence}
      />

      <ProductImages value={imageIds} onChange={setImageIds} max={defaults.maxImages} maxBytes={defaults.maxImageBytes} disabled={disabled} />

      <div className="flex flex-wrap gap-2">
        {!readOnly && (
          <Button type="submit" size="lg" disabled={pending || Boolean(leaveTo)}>
            {pending ? 'Saving…' : product ? 'Save product' : 'Create product'}
          </Button>
        )}
        <Button asChild variant="outline" size="lg">
          <Link to={LIST}>{readOnly ? 'Back' : 'Cancel'}</Link>
        </Button>
        {canDelete && stored && (
          <ConfirmButton
            label="Delete product"
            title="Delete this product?"
            description="A product that has never had stock movements, labels or rate changes is removed for good. Otherwise it is kept and can be deactivated."
            confirmLabel="Delete product"
            destructive
            disabled={pending}
            onConfirm={() =>
              remove.mutate(stored.id, {
                onSuccess: () => {
                  toast.success('Product deleted.')
                  setLeaveTo(LIST)
                },
                onError: (cause) => {
                  const problem = problemOf(cause)
                  if (problem.code === 'product-in-use') setInUse(true)
                  else toast.error(writeMessage(problem))
                },
              })
            }
          />
        )}
      </div>
      <UnsavedGuard when={(isDirty || imagesChanged) && !leaveTo && !readOnly} />
    </form>
  )
}
