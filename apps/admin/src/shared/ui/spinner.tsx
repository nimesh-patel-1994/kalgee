// Hand-written: a labelled busy indicator (the label stays visible, so reduced motion loses nothing).
import { Loader2Icon } from "lucide-react"
import { cn } from "cn"

function Spinner({ label, className }: { label: string; className?: string }) {
  return (
    <div role="status" data-slot="spinner" className={cn("flex items-center justify-center gap-2 p-8 text-sm text-muted-foreground", className)}>
      <Loader2Icon aria-hidden="true" className="size-5 animate-spin motion-reduce:animate-none" />
      <span>{label}</span>
    </div>
  )
}

export { Spinner }
