// Hand-written: an in-text router link with the house focus ring.
import { Link, type LinkProps } from "react-router"
import { cn } from "cn"

function TextLink({ className, ...props }: LinkProps) {
  return (
    <Link
      data-slot="text-link"
      className={cn("rounded-sm text-sm text-primary underline underline-offset-4 outline-none hover:text-accent-foreground focus-visible:ring-3 focus-visible:ring-ring/50", className)}
      {...props}
    />
  )
}

export { TextLink }
