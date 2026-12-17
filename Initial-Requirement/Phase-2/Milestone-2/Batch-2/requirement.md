# WB-2.2.2: Invoice documents

**Milestone:** MS-2.2 (Sales invoicing) | **Phase:** PH-2 | **Day:** 2 | **Status:** ACTIVE (built and tested 2026-12-17; waiting for the CA review of the invoice layout) | **Points planned:** 6 | **Budget:** 90% of the day
**Planned date:** 2026-12-18

## Goal
A saved invoice prints as a GST tax invoice on A4 or an 80 mm thermal roll with the company's branding, downloads as PDF, and is shared by WhatsApp, SMS or email through a secure link, with no messaging provider keys needed.

## Requirements in this batch
| Ref | Requirement (short) | Size (S=1, M=2, L=4) |
|-----|---------------------|----------------------|
| REQ-042, §4.10, §4.21 | GST tax invoice layout (both GSTINs, HSN per line, place of supply, B2B/B2C, batch-wise price, rate-wise tax totals, amount in words), company-branded (logo, terms, bank details, UPI QR); A4 and thermal; PDF download; e-invoice and e-way bill fields reserved, transport details printed when given | L |
| REQ-042, OQ-88 | Share by secure link (30 days, revocable, opens without sign-in); WhatsApp and SMS through the user's own app; email through the platform mail server | M |
| REQ-NFR-007 | CA confirmation of the layout and of the offline numbering (OQ-86) recorded before the batch closes | (no code) |

## Depends on
WB-2.2.1 (stored invoices). PH-1: MigraDoc PDF renderer and embedded fonts, `AmountInWords`, `IBarcodeRenderer` (QR, ZXing.Net), company logo file, bank details and the secret store, `IEmailSender` (platform SMTP), rate limiter.

## Deliverables
- Database: `invoice_share_links` (token hash, expiry, revoked, channel, open count); company settings `invoice_terms`, `upi_id`, `print_bank_on_invoice`. Migration `Ms22InvoiceDocuments`.
- API: invoice PDF (`format=a4|thermal`); share links (create, list, revoke); anonymous shared-invoice PDF by token (rate-limited); email an invoice; company settings gain the three fields.
- Screens: "Print / PDF" and "Share" on the invoice view (copy link, WhatsApp, SMS, email, revoke); invoice settings fields on the company settings page.
- Jobs, integrations: email through the existing platform sender.

## Acceptance criteria
- Given a saved invoice, when it is printed on A4 or thermal or downloaded as PDF, then it shows both GSTINs, HSN per line, place of supply, tax-wise totals and the amount in words (REQ-042 AC 2).
- Given a saved invoice, when the user shares it by WhatsApp, SMS or email, then the recipient gets a link that opens the invoice PDF without signing in (REQ-042 AC 3).
- Given a revoked or expired link, when it is opened, then "This link is no longer valid" is shown and no invoice data is returned.
- Given a company with a UPI ID, when the invoice prints, then a UPI QR for the amount due is on it; without a UPI ID there is no QR.
- Given a cancelled invoice, when it is printed, then it is marked "Cancelled".
- Given the CA's review, when the batch closes, then the confirmation (or the list of changes) of the layout and of OQ-86 is recorded in `docs/CHANGELOG.md` (REQ-NFR-007 AC 1).

## Tests
- Amount-in-words and layout-model unit tests; PDF text checks (PdfPig) for A4 and thermal; QR decode test; share-link expiry, revoke, rate limit and tenancy integration tests; email through a fake sender; UI component tests; one E2E journey.

## Done when (automated check)
Docker running. `dotnet test Kalgee.sln --filter "Batch=WB-2.2.2"` runs at least one test for every backend test ID the specs assign to this batch, with 0 failed and 0 skipped; in `apps/admin`, `npm test -- --run`, `npm run e2e -- --grep @WB-2.2.2` (journey "print, download and share an invoice"), `npm run lint` and `npm run typecheck` pass with 0 failed; the architecture tests pass. A filter that matches no test counts as a failure. Backend test IDs (each needs at least one test with `[Trait("Batch","WB-2.2.2")]`): BE-T-204, BE-T-205, BE-T-206, BE-T-207, BE-T-208, BE-T-209. Admin tests: UI-T-103, UI-T-104. Manual (developer, not automated): the CA review of REQ-NFR-007.

## Scope items
TS-031; BE-086, BE-087; UI-078; SEC-BE-027, SEC-BE-028, SEC-UI-011 (parts). Migration: `Ms22InvoiceDocuments`.

## Out of scope (moves to a later batch)
- Sending through the company's own WhatsApp, SMS or email provider (WB-2.3.4); IRN generation and e-way bill filing (Release 2); credit note and challan PDFs (WB-2.2.4); printing from the phone (PH-6, uses the same PDF and link).

## Definition of done
Built, reviewed and tested within the batch budget; closed out (statuses, changelog, calibration row with `make-plan.ps1 -Action close`). Anything unfinished is CARRIED-OVER to the next batch with the developer's OK.
