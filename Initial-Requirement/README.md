# Kalgee: delivery plan (Release 1)

> Phase → Milestone → Work batch (toolkit 1.5.0, phasing skill). One work batch is one working day and uses at most 90% of the day's usage budget.
> Structure: 4 milestones per phase, 5 work batches per milestone (the last is integration, demo and buffer), 5 working days a week. From MS-1.2 to the end of PH-1 a milestone has 4 work batches (re-sized 2026-11-29).
> Scope: Release 1 of `FeatureListing.md` v1.5 (sections referenced as §n.n): the web system (PH-1 to PH-5) and the ERP Mobile App for staff and owners (PH-6, §14). Release 2 (including the Flutter customer app, §5.14, a separate app) is planned separately.
> Stack: .NET (API), React (Admin Panel and storefront), PostgreSQL, Flutter (ERP Mobile App).
> Written 2026-11-01, PH-6 (mobile) added 2026-11-11. Phase 1 is detailed; later phases are outlines, detailed when they start, after re-planning with the measured points per batch.
> Dates: see [TIMELINE.md](TIMELINE.md) (start 2026-11-14, re-dated after every batch with `node .dev-pipeline/redate.mjs`; the pace can rise from one batch a day to several with `/batch mode until-limit`). Project share of the Claude account: 50% (`/batch share N`).

## How work batches were sized
- Starting estimate: about **6 points per work batch** (S=1, M=2, L=4), roughly one module end to end: table and migration, API, list and form screens, validation, tests, review and the test loop.
- **WB-1.1.1 to WB-1.1.3 are the calibration batches.** After them, and at the end of every milestone, the measured points per batch re-size every batch that has not started (only with the developer's OK).
- Each milestone's 5th work batch adds no new features: integration journey, regression, fixes, demo. It is the buffer that keeps a weekly milestone reliable.
- UI approach: the admin panel is built as working vertical slices on a design system set up in WB-1.1.1 (Hallmark lint every integration batch); the customer storefront starts UI-first (WB-4.2.1: every store screen prototyped and frozen before it is wired).

## Phases
| Phase | Title | Milestones | Work batches | Status |
|-------|-------|------------|--------------|--------|
| [PH-1](Phase-1/requirement.md) | Platform foundation, tenancy, subscriptions and catalogue | 4 | 18 | DONE |
| [PH-2](Phase-2/requirement.md) | Buying, selling and production | 4 | 20 | ACTIVE |
| [PH-3](Phase-3/requirement.md) | Costs, people, exhibitions and GST compliance | 4 | 20 | OUTLINE |
| [PH-4](Phase-4/requirement.md) | eCommerce store | 4 | 20 | OUTLINE |
| [PH-5](Phase-5/requirement.md) | Reports, insights and release readiness | 3 | 15 | OUTLINE |
| [PH-6](Phase-6/requirement.md) | ERP Mobile App (Flutter, Android first then iOS) | 3 | 15 | OUTLINE |
| | **Total** | 22 | **108** (about 22 weeks) | |

The total is an estimate. The web system (PH-1 to PH-5) is 93 work batches (about 18 weeks) and goes live at the end of PH-5; the ERP Mobile App (PH-6, 15 work batches) follows once the web system is complete. It firms up after the calibration batches: if a work batch delivers more than 6 points, phases shrink and merge; if less, they grow.

## Calibration (filled at every batch close-out)
| Work batch | Date | Points planned | Points done | Usage used (% of window) | Points per batch (rolling) | Notes |
|------------|------|----------------|-------------|--------------------------|----------------------------|-------|
| WB-1.1.1 | 2026-11-15 | 6 | 5 | 8 | 5.6 | UI-001 Hallmark floor fixed after close-out (0 FAIL, render tier not run). 5-hour window cost about 46 points. |
| WB-1.1.2 | 2026-11-28 | 6 | 6 | not measured |  | Spread over several sessions and usage resets (2026-11-15 to 2026-11-28), so usage could not be measured. Review 3 rounds, test 1 round. |
| WB-1.1.3 | 2026-11-29 | 6 | 6 | 7 | 6.6 | |
| WB-1.1.4 | 2026-11-29 | 6 | 6 | 5 | 8 | |
| WB-1.1.5 | 2026-11-29 | 5 | 5 | 5 | 8.3 | Integration batch, no new features. Review 1 round, test 1 round. The 5 used by WB-1.1.4 was about 4 by the app reading. |
| WB-1.2.1 | 2026-11-29 | 8 | 8 | 10 | 8.1 | |
| WB-1.2.2 | 2026-11-29 | 8 | 8 | 7 | 9 | |
| WB-1.2.3 | 2026-11-30 | 8 | 8 | 14 | 8.5 | |
| WB-1.2.4 | 2026-11-30 | 6 | 6 | 4 | 6.9 | |
| WB-1.3.0 | 2026-12-05 | 7 | 7 | about 2 | 6.9 (unchanged) | Weekly reading 25 to 27; too small to recalibrate from. Review 1 round plus 5 minor fixes, test 1 round. |
| WB-1.3.1 | 2026-12-05 | 7 | 7 | 8 | 6 | |
| WB-1.3.2 | 2026-12-06 | 7 | 7 | 6 | 7 | |
| WB-1.3.3 | 2026-12-06 | 7 | 7 | 11 | 8.3 | |
| WB-1.3.4 | 2026-12-06 | 5 | 5 | 9 | 9.7 | |
| WB-1.4.1 | 2026-12-06 | 8 | 8 | 12 | 12.1 | |
| WB-1.4.2 | 2026-12-07 | 7 | 7 | 15 | 11.4 | |
| WB-1.4.3 | 2026-12-12 | 8 | 8 | 14 | 10.4 | |
| WB-1.4.4 | 2026-12-12 | 6 | 5 | 6 | 11.1 | |
| WB-2.1.1 | 2026-12-13 | 6 | 6 | 6 | 12.7 | |
| WB-2.1.2 | 2026-12-14 | 6 | 6 | - | 12.7 | weekly reset during the batch; usage not measured |
| WB-2.1.3 | 2026-12-14 | 6 | 6 | 5 | 14.7 | |
| WB-2.1.4 | 2026-12-16 | 6 | 6 | - | 14.7 | weekly reset during the batch; usage not measured; 2 review fix rounds |
| WB-2.1.5 | 2026-12-16 | 5 | 5 | - | 14.7 | weekly reset during the batch; usage not measured; integration batch |
| WB-2.2.1 | 2026-12-17 | 8 | 8 | - | 14.7 | usage not measured (status line stale, window reset); 1 review fix round |
| WB-2.2.3 | 2026-12-18 | 7 | 7 | - | 14.7 | usage not measured (status line stale); 1 review fix round |
| WB-2.2.4 | 2026-12-19 | 6 | 6 | - | 14.7 | usage not measured (status line stale); 1 review fix round; limit reset during the batch |

## Re-plans
| Date | Why | What moved |
|------|-----|------------|
| 2026-11-29 | Rolling 8.3 points per batch against 6 planned (4 measured batches). Approved by the developer | MS-1.2, MS-1.3 and MS-1.4: 5 batches to 4 each (15 to 12); MS-1.1 unchanged. Added: SEC-BE-009 (2 points, WB-1.2.1) and the rest of BUG-004 (1, WB-1.2.4) |
| 2026-11-29 | MS-1.2 | Plan limits stay with notifications; subscription invoices and manual payments moved from old WB-1.2.3 to WB-1.2.2; Razorpay and platform administration (old WB-1.2.4) form WB-1.2.3; integration is WB-1.2.4 |
| 2026-11-29 | MS-1.3 | Units moved to WB-1.3.1; tax master and company defaults to WB-1.3.2; default changes, place of supply and import/export form WB-1.3.3; integration is WB-1.3.4 |
| 2026-11-29 | MS-1.4 | Product import moved to WB-1.4.1; stock engine stays 7 points (WB-1.4.2); alerts, valuation and barcodes joined WB-1.4.3 (9 points); integration and phase gate is WB-1.4.4 |
| 2026-12-05 | Developer asked for a new look before the MS-1.3 screens | WB-1.3.0 added (Slate theme, light and dark, required fields, 7 points) |
| 2026-12-06 | MS-1.3 close-out check of the rolling 9.7 points per batch | Nothing moved. The last five batches finished their 5 to 7 planned points and used 4 to 14% of the 18% budget, so there is room, but MS-1.4 holds the stock engine (concurrency, FEFO) where a larger batch is a risk. Planned 8, 7, 9 and 5 points stay; check again at the close of WB-1.4.2 and re-size the rest of PH-1 and PH-2 with the developer's OK |
| 2026-12-07 | WB-1.4.2 close-out left the approval notifications open (shortcut(BE-054), CHG-102) | Follow-up of WB-1.4.2 (about 2 points) before WB-1.4.3, recorded in `Phase-1/Milestone-4/Batch-2/requirement.md`; WB-1.4.2 stays DONE; no batch added to `delivery.json` (CHG-103, waiting for G2) |
| 2026-11-29 | WB-1.2.1 budget | Developer raised the weekly stop for this batch only from 55% to 95%; nothing moved, 10 points used |

## ERP Mobile App (PH-6) and mobile-ready APIs
- The ERP Mobile App is for Company Admins and Company Staff only, with the Must and Should features of `FeatureListing.md` §14.2 and §14.3 (about 15 screen groups); heavy set-up and analysis stay on the web (§14.6). Offline works for sales and stall billing and stock scans only; scanning is by camera only.
- It uses the same APIs, rules, permissions and module structure as the web panel. So that PH-6 needs no API rework, every phase from PH-1 builds the mobile-ready conventions of §14.4 (versioned routes, paginated lists, idempotent creates, device sessions and push tokens, offline invoice sync, attachments, push notifications). They are listed in each phase's "Mobile-readiness" section and in the work batches they touch: WB-1.1.1, WB-1.1.2, WB-1.1.5, WB-2.1.2, WB-2.2.1, WB-2.2.2, WB-2.4.2, WB-3.1.1, WB-3.1.3, WB-3.1.4, WB-3.2.3, WB-3.3.2, WB-4.3.1, WB-5.2.4, WB-5.3.1, WB-5.3.2. They add no points; the calibration batches show if any batch needs re-sizing.
- The Flutter customer storefront app (§5.14) is a separate app in Release 2 and is not in this plan.
- Open points before PH-6: iOS needs an Apple developer account and a Mac; offline invoice numbering is agreed with the CA (WB-2.2.2); a Firebase project is needed for push notifications.
