// UI-041, UI-042: user-facing text for the refusals of imports and exports.
import type { AppProblem } from '@/api/problem'
import { writeMessage } from '@/features/access/messages'
import { formatNumber } from '@/shared/lib/format'

export const MAX_FILE_BYTES = 5 * 1024 * 1024
export const TOO_LARGE = 'The file is larger than 5 MB.'
export const WRONG_TYPE = 'Choose an .xlsx or .csv file.'
export const ROWS_CHANGED = 'The data changed since the preview, so nothing was imported. Check the marked rows and confirm again.'

export function uploadMessage(problem: AppProblem) {
  if (problem.status === 413) return TOO_LARGE
  if (problem.status === 415) return 'Use an Excel (.xlsx) or UTF-8 CSV file.'
  if (problem.code === 'template-mismatch') {
    const { missingColumns = [], unknownColumns = [] } = problem.importFile ?? {}
    return [
      "The file's columns do not match the template.",
      missingColumns.length > 0 && `Missing: ${missingColumns.join(', ')}.`,
      unknownColumns.length > 0 && `Unknown: ${unknownColumns.join(', ')}.`,
    ]
      .filter(Boolean)
      .join(' ')
  }
  if (problem.code === 'import-empty') return 'The file has no data rows.'
  if (problem.code === 'import-too-many-rows') return `The file has more than ${formatNumber(problem.importFile?.maxRows ?? 5000)} rows. Split it and upload the parts.`
  if (problem.code === 'file-unreadable') return 'The file could not be read. Copy the rows into a new template and upload it again.'
  return problem.fieldErrors.file?.join(' ') ?? writeMessage(problem)
}

/** A refused fix, re-validation or confirmation. */
export function jobMessage(problem: AppProblem) {
  if (problem.code === 'conflict-version') return 'This import changed since you opened it. The latest state is shown.'
  if (problem.code === 'import-not-editable') return 'This import can no longer be changed. The latest state is shown.'
  if (problem.code === 'rows-changed') return ROWS_CHANGED
  if (problem.code === 'import-has-no-valid-rows') return 'There is no valid row to import.'
  if (problem.code === 'import-not-ready') return 'This import is not ready to be confirmed. The latest state is shown.'
  return writeMessage(problem)
}

export function exportMessage(problem: AppProblem) {
  if (problem.code === 'export-too-large') return 'Too many records to export (more than 50,000). Narrow the search and export again.'
  return `The export failed. ${writeMessage(problem)}`
}
