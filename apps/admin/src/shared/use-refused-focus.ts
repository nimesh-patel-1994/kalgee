// Fields are disabled while a request runs, so the focus moves to the field the server refused when it ends.
import { useEffect, useState } from 'react'
import type { FieldValues, Path, UseFormSetFocus } from 'react-hook-form'

export function useRefusedFocus<T extends FieldValues>(setFocus: UseFormSetFocus<T>, pending: boolean) {
  const [refused, setRefused] = useState<Path<T>>()
  useEffect(() => {
    if (refused && !pending) setFocus(refused)
  }, [refused, pending, setFocus])
  return setRefused
}
