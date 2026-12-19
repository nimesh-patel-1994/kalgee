# WB-2.2.4: Returns, credit notes and delivery challans

**Milestone:** MS-2.2 (Sales invoicing) | **Phase:** PH-2 | **Day:** 4 | **Status:** DONE 2026-12-19 | **Points planned:** 6 | **Budget:** 90% of the day
**Planned date:** 2026-12-22

## Goal
Goods a customer returns come back to the same batch with a credit note of the same B2B or B2C type, stock sent out without a sale goes on a delivery challan and is invoiced only for what sells, and sales tax is totalled separately for B2B and B2C.

## Requirements in this batch
| Ref | Requirement (short) | Size (S=1, M=2, L=4) |
|-----|---------------------|----------------------|
| REQ-045, §4.10, §4.17 | Credit note against an invoice: stock back to the same batch (or not restocked when damaged), tax reversed at the invoice's rates, B2B/B2C inherited, customer balance reduced; PDF | M |
| REQ-088, §4.21 | Delivery challan for exhibition or on approval: stock leaves available stock without an invoice; invoice from the challan for the sold units only; unsold units returned; PDF | M |
| REQ-045 | Sales tax summary for a period with B2B and B2C (and credit notes) totalled separately | S |
| REQ-087 (hook only) | 6-digit HSN check built and switched off until WB-3.4.1 (OQ-97) | S |

## Depends on
WB-2.2.3 (balances and ledger include credit notes). WB-2.2.1: invoice lines with batch and stored rates. Stock engine: `IncreaseLine` (back to a named batch), `IssueLine` with a pinned batch. MS-2.1: debit-note pattern (pro-rata reversal).

## Deliverables
- Database: `credit_notes`, `credit_note_lines`, `delivery_challans`, `delivery_challan_lines`; `sales_invoice_lines.returned_qty` and `delivery_challan_line_id` used. Migration `Ms22ReturnsAndChallans`.
- API: credit notes (create, list, view, PDF); delivery challans (create, list, view, return unsold stock, PDF); invoice create from a challan; sales tax summary.
- Screens: "Return goods" on the invoice view and credit note list/view; challan list, form, view with "Invoice sold units" and "Return unsold"; sales tax summary page.
- Jobs, integrations: -

## Acceptance criteria
- Given a B2B invoice, when a credit note is raised against it, then the credit note is B2B and stock returns to the same batch (REQ-045 AC 1).
- Given B2B and B2C invoices and a credit note in a month, when the tax summary opens, then B2B and B2C are totalled separately (REQ-045 AC 2).
- Given a return of more than sold minus already returned, then it is refused and nothing changes.
- Given stock sent on approval, when the challan is saved, then stock leaves available stock without an invoice (REQ-088 AC 1).
- Given part of the challan stock is sold, when the invoice is created from the challan, then it covers only the sold units and stock does not move again (REQ-088 AC 2).
- Given unsold challan units, when they are returned, then they are back in the same batches and the challan closes when nothing is left open.

## Tests
- Credit-note reversal and challan quantity unit tests; stock, concurrency and idempotency integration tests; tax summary test; PDF text checks; cross-tenant cases; UI component tests; one E2E journey.

## Done when (automated check)
Docker running. `dotnet test Kalgee.sln --filter "Batch=WB-2.2.4"` runs at least one test for every backend test ID the specs assign to this batch, with 0 failed and 0 skipped; in `apps/admin`, `npm test -- --run`, `npm run e2e -- --grep @WB-2.2.4` (journey "credit note and a challan invoiced in part"), `npm run lint` and `npm run typecheck` pass with 0 failed; the architecture tests pass. A filter that matches no test counts as a failure. Backend test IDs (each needs at least one test with `[Trait("Batch","WB-2.2.4")]`): BE-T-218, BE-T-219, BE-T-220, BE-T-221, BE-T-222, BE-T-223, BE-T-224. Admin tests: UI-T-107 to UI-T-109.

## Scope items
TS-033; BE-091, BE-092, BE-093; UI-081, UI-082, UI-083; SEC-BE-026, SEC-BE-027, SEC-UI-011 (parts). Migration: `Ms22ReturnsAndChallans`.

## Assumptions awaiting the CA

- OQ-100 (CA) [ASSUMPTION]: each credit note is rounded to whole rupees on its own, like an invoice. After a full return in several notes this can leave up to 0.50 rupee of residue per note against the invoice, shown as a small outstanding amount or customer credit. Example: three lines of 100.40 make an invoice of 301 (301.20 rounded); three notes of 100.40 each round to 100, so 1 rupee stays on the invoice. Question for the CA: should the last return take the remainder of the invoice grand total (so the notes add up to the invoice exactly)? Built as per-note rounding until answered; taxable and tax of a line already add up exactly (the last quantity takes the remainder).

## Out of scope (moves to a later batch)
- Sales debit notes, cash refunds (later); exhibition stall billing and stock transfer (PH-3, reuses the challan); the GST ledger and CA pack (WB-3.4.1 to WB-3.4.3); the turnover popups and switching the HSN check on (WB-3.4.1).

## Definition of done
Built, reviewed and tested within the batch budget; closed out (statuses, changelog, calibration row with `make-plan.ps1 -Action close`). Anything unfinished is CARRIED-OVER to the next batch with the developer's OK.
