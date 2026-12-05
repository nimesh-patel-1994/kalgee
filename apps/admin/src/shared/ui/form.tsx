// Hand-written form helpers (the shadcn `form` copy could not be added in WB-1.1.1): a labelled field with its
// error linked by `aria-describedby`, and the message boxes of a form. Used with React Hook Form's `register`.
import * as React from "react"
import { cn } from "cn"
import { Label } from "@/shared/ui/label"
import { useAfterPress } from "@/shared/use-after-press"

interface FieldControlProps {
  id: string
  "aria-invalid": boolean
  "aria-describedby": string | undefined
  /** Not the native `required`, so the browser shows no pop-up of its own. */
  "aria-required"?: true
}

/** The title of a field or choice group; a required one gets the asterisk of `index.css`, which is not part of its text. */
function FieldTitle({ required, children }: { required?: boolean; children: React.ReactNode }) {
  return required ? <span data-required-mark="">{children}</span> : <>{children}</>
}

function FormField({
  label,
  required,
  error: latestError,
  hint,
  className,
  children,
}: {
  label: string
  /** Marks the title and announces the control as required. */
  required?: boolean
  /** Validation or server message; marks the control invalid. */
  error?: string
  hint?: string
  className?: string
  /** Renders the control; spread the given props on it. */
  children: (control: FieldControlProps) => React.ReactNode
}) {
  const id = React.useId()
  const error = useAfterPress(latestError)
  const hintId = hint ? `${id}-hint` : undefined
  const errorId = error ? `${id}-error` : undefined
  return (
    <div data-slot="form-field" className={cn("grid gap-1.5", className)}>
      <Label htmlFor={id}>
        <FieldTitle required={required}>{label}</FieldTitle>
      </Label>
      {children({
        id,
        "aria-invalid": Boolean(error),
        "aria-describedby": [hintId, errorId].filter(Boolean).join(" ") || undefined,
        ...(required && { "aria-required": true as const }),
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
      className={cn("rounded-md border border-destructive/40 bg-danger-muted px-3 py-2 text-sm text-destructive", className)}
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
      className={cn("rounded-md border border-primary/30 bg-accent px-3 py-2 text-sm text-accent-foreground", className)}
      {...props}
    />
  )
}

export { FieldTitle, FormField, FormError, FormNotice }
