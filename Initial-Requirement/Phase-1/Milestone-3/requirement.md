# MS-1.3: Company setup and master data

**Phase:** PH-1 | **Status:** DONE 2026-12-06 14:44 (accepted by the developer) | **Week:** 3 | **Work batches:** 5 (WB-1.3.0 added 2026-12-05) | **Points planned:** 33

## Goal and end-of-week demo
A Company Admin configures the company (profile, Master Configuration with keys, tax defaults) and maintains every master, including bulk import and export.

## Work batches and how they connect
| Work batch | Title | Depends on | Produces for later batches |
|------------|-------|------------|----------------------------|
| WB-1.3.0 | Slate theme, light and dark, required fields | MS-1.2. | Theme roles, shared components, required-field marks |
| WB-1.3.1 | Company settings, Master Configuration and units | WB-1.2.2, WB-1.2.3. | `company_settings`, `master_configuration`, `units`, `unit_conversions`. |
| WB-1.3.2 | Catalogue masters, tax master and company tax defaults | WB-1.2.3, WB-1.3.1. | `categories`, `brands`, `suppliers`, `tax_systems`, `tax_rates`, `hsn_codes`, `company_tax_defaults`. |
| WB-1.3.3 | Tax default changes, place of supply and import/export | WB-1.3.1, WB-1.3.2. | `tax_rate_changes`, `import_jobs`, `import_rows`. |
| WB-1.3.4 | Integration: company setup and masters (milestone demo) | WB-1.3.1 to WB-1.3.3. | Demo script and regression results |

```mermaid
flowchart LR
  B1["WB-1.3.1"] --> B2["WB-1.3.2"]
  B2 --> B3["WB-1.3.3"]
  B3 --> B4["WB-1.3.4"]
```

## Integration points
Each work batch builds on the tables, endpoints, services and screens of the batch before it (see "Depends on" and "Produces"); the last batch (WB-1.3.4) joins them into one end-to-end journey, runs the regression of earlier milestones and prepares the demo. Shared building blocks used across batches: the tenant filter and authorisation policy (MS-1.1), the audit log (WB-1.1.3), the import framework (WB-1.3.3) and the stock engine (WB-1.4.2).

## Complete requirement of the milestone
- **Company settings, Master Configuration and units:** The Company Admin sets up the company, switches modules and channels on and off from one Master Configuration table with keys stored safely, sees the subscription, and keeps units of measure.
- **Catalogue masters, tax master and company tax defaults:** Categories, brands and suppliers are maintained per company with global categories shared; the tax master and company tax defaults exist.
- **Tax default changes, place of supply and import/export:** Tax default changes reach only the right products, place of supply is decided from state codes, and one import and export flow serves the masters.
- **Integration: company setup and masters (milestone demo):** A new company is fully set up from zero (settings, Master Configuration, tax, masters by import); regression and demo.

**Milestone acceptance:**
- Given WhatsApp switched on without keys, when the Admin saves, then it stays inactive and says keys are needed.
- Given a global Food category, when a company lists categories, then it sees the global ones and its own, and cannot edit the global ones.
- Given default 6% + 6% and a product overridden to 2.5% + 2.5%, when the default becomes 9% + 9%, then only products on the default change.
- Given a file with one row naming an unknown unit, when it is previewed, then that row is marked with the error and the others are valid.

## Specs approval
Gate G2 for this milestone: the specs of all its work batches are approved on day 1; batches then run day by day without stopping except for failures.

## Definition of done (milestone)
Every work batch DONE or carried over with the developer's OK, the integration batch passed (end-to-end journey, smoke, regression of earlier milestones), the demo accepted.
