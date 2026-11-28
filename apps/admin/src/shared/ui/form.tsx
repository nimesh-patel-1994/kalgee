// Hand-written form helpers (the shadcn `form` copy could not be added in WB-1.1.1): a labelled field with its
// error linked by `aria-describedby`, and the message boxes of a form. Used with React Hook Form's `register`.
import * as React from "react"
import { cn } from "cn"
import { Label } from "@/shared/ui/label"

interface FieldControlProps {
  id: string
  "aria-invalid": boolean
  "aria-describedby": string | undefined
}

function FormField({
  label,
  error,
  hint,
  className,
  children,
}: {
  label: string
  /** Validation or server message; marks the control invalid. */
  error?: string
  hint?: string
  className?: string
  /** Renders the control; spread the given props on it. */
  children: (control: FieldControlProps) => React.ReactNode
}) {
  const id = React.useId()
  const hintId = hint ? `${id}-hint` : undefined
  const errorId = error ? `${id}-error` : undefined
  return (
    <div data-slot="form-field" className={cn("grid gap-1.5", className)}>
      <Label htmlFor={id}>{label}</Label>
      {children({
        id,
        "aria-invalid": Boolean(error),
        "aria-describedby": [hintId, errorId].filter(Boolean).join(" ") || undefined,
      })}
      {hint && (
        <p id={hintId} className="text-sm text-muted-foreground">
          {hint}
        </p>
      )}
      {error && (
        <p id={errorId} className="text-sm text-destructive">
          {error}
        </p>
      )}
    </div>
  )
}

/** Form-level failure; announced at once. */
function FormError({ className, ...props }: React.ComponentProps<"div">) {
  return (
    <div
      role="alert"
      data-slot="form-error"
      className={cn("rounded-md border border-destructive/40 bg-destructive/10 px-3 py-2 text-sm text-destructive", className)}
      {...props}
    />
  )
}

/** Neutral or success notice; announced politely. */
function FormNotice({ className, ...props }: React.ComponentProps<"div">) {
  return (
    <div
      role="status"
      data-slot="form-notice"
      className={cn("rounded-md border border-primary-200 bg-primary-50 px-3 py-2 text-sm text-primary-800", className)}
      {...props}
    />
  )
}

export { FormField, FormError, FormNotice }
