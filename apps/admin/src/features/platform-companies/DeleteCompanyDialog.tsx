// UI-017: deleting needs the company name typed in an alert dialog.
import { useState } from 'react'
import { useNavigate } from 'react-router'
import { toast } from 'sonner'
import { writeMessage } from '@/features/access/messages'
import { problemOf } from '@/features/auth/messages'
import {
  AlertDialog,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
  AlertDialogTrigger,
} from '@/shared/ui/alert-dialog'
import { Button } from '@/shared/ui/button'
import { FormError, FormField } from '@/shared/ui/form'
import { Input } from '@/shared/ui/input'
import { useDeleteCompanyMutation, type Company } from './api'

export function DeleteCompanyDialog({ company }: { company: Company }) {
  const [open, setOpen] = useState(false)
  const [typed, setTyped] = useState('')
  const [touched, setTouched] = useState(false)
  const remove = useDeleteCompanyMutation(company.id)
  const navigate = useNavigate()

  return (
    <AlertDialog
      open={open}
      onOpenChange={(next) => {
        setOpen(next)
        setTyped('')
        setTouched(false)
        remove.reset()
      }}
    >
      <AlertDialogTrigger asChild>
        <Button type="button" variant="destructive">
          Delete
        </Button>
      </AlertDialogTrigger>
      <AlertDialogContent>
        <AlertDialogHeader>
          <AlertDialogTitle>Delete {company.name}?</AlertDialogTitle>
          <AlertDialogDescription>
            Its users are signed out and cannot sign in. The company is hidden from the list; its data is kept.
          </AlertDialogDescription>
        </AlertDialogHeader>
        <form
          className="grid gap-4"
          onSubmit={(event) => {
            event.preventDefault()
            setTouched(true)
            if (typed.trim() !== company.name || remove.isPending) return
            remove.mutate(undefined, {
              onSuccess: () => {
                toast.success(`${company.name} was deleted.`)
                void navigate('/platform/companies')
              },
            })
          }}
        >
          {remove.isError && <FormError>{writeMessage(problemOf(remove.error))}</FormError>}
          <FormField label="Company name" required hint={`Type "${company.name}" to confirm.`} error={touched && !typed.trim() ? 'Enter the company name.' : undefined}>
            {(control) => <Input {...control} value={typed} autoComplete="off" onChange={(event) => setTyped(event.target.value)} onBlur={() => setTouched(true)} />}
          </FormField>
          <AlertDialogFooter>
            <AlertDialogCancel type="button">Cancel</AlertDialogCancel>
            <Button type="submit" variant="destructive" disabled={typed.trim() !== company.name || remove.isPending}>
              Delete company
            </Button>
          </AlertDialogFooter>
        </form>
      </AlertDialogContent>
    </AlertDialog>
  )
}
