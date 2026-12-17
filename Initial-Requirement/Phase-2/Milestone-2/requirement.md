# MS-2.2: Sales invoicing

**Phase:** PH-2 | **Status:** PLANNED | **Week:** 6 | **Points planned:** 29 (batches sized 32: WB-2.2.1 is 8, WB-2.2.3 is 7; carry-over candidates named in each file)

## Goal and end-of-week demo
GST tax invoices with batch-wise FEFO stock, documents, payments, returns and delivery challans.

## Work batches and how they connect
| Work batch | Title | Depends on | Requirement refs |
|------------|-------|------------|------------------|
| WB-2.2.1 | Sales invoice core | MS-2.1 (previous milestone) | §4.10, §4.17, §4.21 |
| WB-2.2.2 | Invoice documents | WB-2.2.1 | §4.10, §4.21 |
| WB-2.2.3 | Payments and receivables | WB-2.2.2 | §4.10, §4.21 |
| WB-2.2.4 | Returns, credit notes and delivery challans | WB-2.2.3 | §4.10, §4.21 |
| WB-2.2.5 | Integration: sales | WB-2.2.4 | MS-2.2 |

```mermaid
flowchart LR
  B1["WB-2.2.1"] --> B2["WB-2.2.2"]
  B2["WB-2.2.2"] --> B3["WB-2.2.3"]
  B3["WB-2.2.3"] --> B4["WB-2.2.4"]
  B4["WB-2.2.4"] --> B5["WB-2.2.5"]
```

## Integration points
Each work batch builds on the tables, endpoints, services and screens of the batch before it (see "Depends on" and "Produces"); the last batch (WB-2.2.5) joins them into one end-to-end journey, runs the regression of earlier milestones and prepares the demo. Shared building blocks used across batches: the tenant filter and authorisation policy (MS-1.1), the audit log (WB-1.1.3), the import framework (WB-1.3.4) and the stock engine (WB-1.4.2). From MS-2.1: document numbers, the document-lock-then-item-lock order, idempotency completed in the posting transaction, the payment/allocation/ageing pattern and the MigraDoc PDF renderer.

## Complete requirement of the milestone
REQ-041 to REQ-045, REQ-088, REQ-146 and REQ-NFR-007 (plus the open part of REQ-085: place of supply on sales bills, and the switched-off groundwork of REQ-087), detailed in the batch files: GST sales invoices with FEFO batches and no negative stock, B2B/B2C, financial-year numbering, A4 and thermal documents with sharing by link, receipts, customer ledger and ageing, turnover, offline invoice sync for the PH-6 app, credit notes, delivery challans and B2B/B2C tax totals. The defaults used for every open point (35 items, CA items marked) are in WB-2.2.1, section "Assumptions to confirm (MS-2.2)".

**Milestone acceptance:**
- Given the milestone demo script, when the developer follows it, then every step works without manual fixes.

## Specs approval
Gate G2 for this milestone: the specs of all its work batches are approved on day 1; batches then run day by day without stopping except for failures. **G2: approved in advance by the developer on 2026-12-17** (assumptions OQ-65 to OQ-99 still to be checked).

## Definition of done (milestone)
Every work batch DONE or carried over with the developer's OK, the integration batch passed (end-to-end journey, smoke, regression of earlier milestones), the demo accepted.
