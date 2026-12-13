# Phases: ERPKalagee

> Delivery plan. Requirements are grouped into small phases that each end in something you can run or see. Only the ACTIVE phase gets full
> specs and code; later phases stay outlines until they start (this keeps every session small and cheap). Managed by `/phase` and the `phasing` skill.
> Phase status: `PH-n [PLANNED|ACTIVE|DELIVERED|SKIPPED <date time>]`. Items carry `@PH-n` after their status tag.
>
> **The detailed plan is in `Initial-Requirement/`** (`plan_root` in `.dev-pipeline/delivery.json`): `README.md` (overview, calibration, re-plans), `Phase-p/requirement.md`, `Phase-p/Milestone-m/requirement.md` and `Phase-p/Milestone-m/Batch-b/requirement.md` (one work batch = one working day). `Initial-Requirement/TIMELINE.md` holds the rough dates, re-dated by `node .dev-pipeline/redate.mjs`. This file is the summary.

ui_first: no                    <!-- the Admin Panel is built as working vertical slices on a design system (WB-1.1.1); only the storefront is UI-first (WB-4.2.1) -->
design_freeze: n/a              <!-- n/a | open | FROZEN <date time> ; the storefront design is frozen at the end of WB-4.2.1 -->
size: auto                      <!-- structure is hierarchy: work batches of about 6 points (S=1 M=2 L=4) -->
points_per_usage_pct: unknown   <!-- calibrated after the first batches; WB-1.1.1 to WB-1.1.3 are the calibration batches -->

## Plan
| Phase (kind) | Goal | Deliverable (what you can run or see) | REQ items | Points | Depends on | Status |
|-------|------|----------------------------------------|-----------|--------|------------|--------|
| PH-1 (walking skeleton + foundation) | Platform foundation, tenancy, subscriptions and catalogue | Super Admin creates companies and plans; Company Admin logs in, sets up the company, staff and permissions, maintains master data and products, holds correct stock (lots, batches, FEFO, no negative stock) with alerts and valuation | `@PH-1` in `docs/requirements.md` | 114 | none | PH-1 [DELIVERED 2026-12-13 11:34] |
| PH-2 | Buying, selling and production | Purchases, GST sales invoices with FEFO stock, customers, offers, messaging channels, full production flow with QA and batch pricing | `@PH-2` | 116 (est.) | PH-1 | PH-2 [ACTIVE 2026-12-13 11:50] (MS-2.1 G2 approved 2026-12-13; next WB-2.1.1) |
| PH-3 | Costs, people, exhibitions and GST compliance | Expenses, batch costing, stock counts, payroll, exhibition billing, marketing campaigns, GST ledger and CA pack | `@PH-3` | 116 (est.) | PH-2 | PH-3 [PLANNED 2026-11-14 10:50] (outline) |
| PH-4 | eCommerce store | Per-company store on its own domain: catalogue, checkout (Razorpay, COD), accounts, online order handling, content, reviews, complaints | `@PH-4` | 116 (est.) | PH-3 | PH-4 [PLANNED 2026-11-14 10:50] (outline) |
| PH-5 | Reports, insights and release readiness | All reports and profit analytics, owner insights, platform features, security, performance, UAT, go-live of the web Release 1 | `@PH-5` | 87 (est.) | PH-4 | PH-5 [PLANNED 2026-11-14 10:50] (outline) |
| PH-6 | ERP Mobile App (Flutter) | Android (then iOS) staff and owner app: sign-in, dashboard, stock lookup and scan, quick and stall billing with offline queue, online orders, GRN, production and QA, approvals, expenses, owner insights | `@PH-6` | 87 (est.) | PH-5 | PH-6 [PLANNED 2026-11-14 10:50] (outline) |

Total 108 work batches (22 milestones). Rough dates: `Initial-Requirement/TIMELINE.md` (one work batch a day, no holidays listed yet).

## Phase details
Detailed in `Initial-Requirement/Phase-p/requirement.md`: goal, requirements covered, milestones, cross-milestone contracts, risks and definition of done. Specs (tech-spec, scopes, API contract, security) are written only for the ACTIVE phase (PH-2 now); each milestone's specs are approved (G2) on its first day.

## Backlog (agreed but not yet in a phase)
Items tagged `[Release 2]` or later in `Initial-Requirement/FeatureListing.md` (tagged `@backlog` in `docs/requirements.md`), including the Flutter customer storefront app (§5.14).

## Calibration (filled at each phase gate)
| Phase | Points planned | Points done | Usage used (%) | Percent per point | Cached tokens read / written (Settings > Usage) | Rounds (review/test) | Notes |
|-------|----------------|-------------|----------------|-------------------|--------------------------------------------------|----------------------|-------|
| PH-1 | 115 | 113 | 143 (weekly points, 17 batch rows) | 1.27 | not recorded | see test reports | Accepted by the developer 2026-12-13 after the demo |
