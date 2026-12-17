undefined apps/admin | docs/test-results/WB-1.3.0.md §3: AC-1, AC-2 src/shared/required-fields.test.tsx (UI-T-064), e2e/theme.spec.ts (UI-T-066); AC-3 required-fields.test.tsx (UI-T-065); AC-4 e2e/theme.spec.ts (asterisk and accessible name) |undefined apps/admin | docs/test-results/WB-1.3.0.md §3: AC-1, AC-2 src/shared/theme.test.tsx (UI-T-062), e2e/theme.spec.ts (a chosen Light theme stays after a reload); AC-3 e2e/theme.spec.ts (UI-T-066), src/design-system.test.ts (UI-T-061) |# Traceability — ERPKalagee

> One row per requirement. Updated by every agent that touches a linked item.
> Test names per work batch: `docs/test-results/WB-<id>.md` (section 3 maps every acceptance criterion and BE-T/UI-T scenario to a named test). Item status: TS-001, BE-001..005 and UI-002 are IMPLEMENTED (WB-1.1.1); BE-006 and UI-001 wait for two manual confirmations, so the REQ rows below stay NEW.
> A requirement is IMPLEMENTED only when every linked item is IMPLEMENTED and tests pass.
> Phase and work batch follow the plan in `Initial-Requirement/`; `backlog` = Release 2, no phase. Columns after "Work batch" stay "-" until specs exist.
> PH-1 specs (CHG-002): "Scope items" lists BE items, then UI items. MS-1.1 items are in full detail; MS-1.2 to MS-1.4 items are item-level until their milestone G2 (MS-1.4 detail written 2026-12-06, CHG-092, waiting for G2). Mobile and cloud scopes are not applicable in PH-1.
> PH-2 MS-2.1 specs (CHG-127, 2026-12-13, waiting for G2): REQ-038, REQ-039, REQ-040, REQ-079 rows filled with TS-025 to TS-029, BE-071 to BE-081, UI-065 to UI-073, SEC-BE-023 to SEC-BE-025, SEC-UI-010; the Tests column lists the planned scenario IDs until test results exist. No mobile or cloud scope in MS-2.1.
> PH-2 MS-2.2 specs (CHG-163, 2026-12-17, waiting for G2): REQ-041 to REQ-045, REQ-088, REQ-146, REQ-NFR-007 rows filled and the PH-2 part of REQ-085 added, with TS-030 to TS-034, BE-082 to BE-094, UI-074 to UI-084, SEC-BE-026 to SEC-BE-029, SEC-UI-011; the Tests column lists planned scenario IDs. REQ-086 and REQ-087 (PH-3) only get groundwork (turnover read BE-089, switched-off HSN hook BE-093) and keep their PH-3 rows. No mobile scope (the sync endpoint is API only; the app is PH-6) and no cloud scope in MS-2.2.

| REQ | Phase | Work batch | Tech spec | Scope items | Security | Code | Tests | Status |
|-----|-------|------------|-----------|-------------|----------|------|-------|--------|
| REQ-001 | PH-1 | WB-1.1.3 | TS-003 | BE-011, BE-012, BE-013, BE-015, BE-017, BE-063; UI-005, UI-009, UI-010, UI-011, UI-012, UI-014, UI-056 | SEC-BE-006, SEC-UI-003 | src/, apps/admin | WB-1.1.3 part: docs/test-results/WB-1.1.3.md §4 | IMPLEMENTED 2026-12-12 14:20 |
| REQ-002 | PH-1 | WB-1.1.2 | TS-002 | BE-007, BE-008, BE-010; UI-003, UI-004, UI-005, UI-006 | SEC-BE-001, SEC-BE-002, SEC-BE-005, SEC-UI-001 | src/, apps/admin | docs/test-results/WB-1.1.2.md §4 | IMPLEMENTED 2026-11-29 01:50 |
| REQ-003 | PH-1 | WB-1.1.2 | TS-002 | BE-008, BE-009; UI-003, UI-007, UI-008 | SEC-BE-004, SEC-012 | src/, apps/admin | docs/test-results/WB-1.1.2.md §4 | IMPLEMENTED 2026-11-29 01:50 |
| REQ-004 | PH-1 | WB-1.1.3, WB-1.2.3, WB-1.2.4 | TS-004, TS-011, TS-023 | BE-014, BE-033, BE-067; UI-013, UI-030, UI-057 | SEC-005 | src/, apps/admin, tests/ | WB-1.1.3 part: docs/test-results/WB-1.1.3.md §4; WB-1.2.3 part: docs/test-results/WB-1.2.3.md §3 (AC-1, AC-2 pass: BE-T-088, UI-T-031); WB-1.2.4: docs/test-results/WB-1.2.4.md §3 (history names: BE-T-134, UI-T-060, live demo steps 25, 26) | IMPLEMENTED 2026-11-30 07:47 |
| REQ-005 | PH-1 | WB-1.1.4 | TS-005 | BE-016, BE-017; UI-015, UI-016, UI-017 | SEC-BE-006 | src/, apps/admin | docs/test-results/WB-1.1.4.md §4 | IMPLEMENTED 2026-11-29 03:12 |
| REQ-006 | PH-1 | WB-1.1.4 | TS-005 | BE-016, BE-036; UI-016 | SEC-BE-006, SEC-005 | src/, apps/admin | WB-1.1.4 part: docs/test-results/WB-1.1.4.md §4 | IMPLEMENTED 2026-12-12 14:20 |
| REQ-007 | PH-1 | WB-1.1.4 | TS-006 | BE-018, BE-033; UI-017, UI-018 | SEC-008, SEC-UI-006 | src/, apps/admin | WB-1.1.4 part: docs/test-results/WB-1.1.4.md §4 | IN-PROGRESS 2026-11-29 03:12 |
| REQ-008 | PH-1 | WB-1.2.1, WB-1.2.4 | TS-008 | BE-021, BE-024; UI-020 | - | src/, apps/admin | WB-1.2.1 part: docs/test-results/WB-1.2.1.md §3 (AC-1: BE-T-076, UI-T-021, `@WB-1.2.1` journey; AC-2: WB-1.2.2 and later); WB-1.2.4: docs/test-results/WB-1.2.4.md §3 (journey BE-T-090, J-6 (UI-T-033)) | IN-PROGRESS 2026-11-29 17:52 |
| REQ-009 | PH-1 | WB-1.2.1, WB-1.2.2, WB-1.2.4 | TS-005, TS-008, TS-009, TS-010 | BE-016, BE-022, BE-023, BE-026; UI-021 | SEC-BE-004, SEC-BE-016 | src/, apps/admin | WB-1.2.1 part: docs/test-results/WB-1.2.1.md §3 (AC-1: BE-T-078, BE-T-125, BE-T-126; AC-2: BE-T-077, UI-T-022, `@WB-1.2.1` journey; AC-3: BE-T-081, docs/test-results/WB-1.2.2.md §3); WB-1.2.4: docs/test-results/WB-1.2.4.md §3 (MilestoneJourneyTests `Acceptance1_PlanEndingToday_IsSuspendedOnDayFour_AndItsUsersCannotSignIn`, BE-T-090, J-6 mock and live) | IMPLEMENTED 2026-11-29 21:43 |
| REQ-010 | PH-1 | WB-1.2.2, WB-1.2.4 | TS-009 | BE-024, BE-025; UI-023 | SEC-013, SEC-BE-016 | - | WB-1.2.2 part: docs/test-results/WB-1.2.2.md §3 (AC-1: BE-T-079, UI-T-024; AC-2: BE-T-080); WB-1.2.4: docs/test-results/WB-1.2.4.md §3 (MilestoneJourneyTests `Acceptance2_TheSixthStaffUserOnAPlanOfFive_IsRefusedWithTheLimitAndAnUpgradeHint`, J-6 mock and live) | IN-PROGRESS 2026-11-29 21:43 |
| REQ-011 | PH-1 | WB-1.2.2, WB-1.2.3, WB-1.2.4 | TS-010, TS-022 | BE-027, BE-028, BE-065; UI-024, UI-025 | SEC-BE-011, SEC-UI-004, SEC-BE-016 | src/, apps/admin, tests/ | WB-1.2.2 part: docs/test-results/WB-1.2.2.md §3; WB-1.2.3 part: docs/test-results/WB-1.2.3.md §3 (AC-2, AC-3 pass: BE-T-083, BE-T-130, BE-T-131, BE-T-132, UI-T-025, UI-T-026, UI-T-059; AC-1 manual pending BE-M-001); WB-1.2.4: docs/test-results/WB-1.2.4.md §3 (MilestoneJourneyTests `Acceptance3_ASignedWebhookForARenewal_MarksTheInvoicePaidAndExtendsTheSubscription`; BE-M-001 still pending); BE-M-001 passed 2026-12-05 (developer, Razorpay test mode: docs/test-results/WB-1.2.3.md §7) | IMPLEMENTED 2026-12-05 12:36 |
| REQ-012 | backlog | - | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-013 | PH-1 | WB-1.2.3 | TS-011 | BE-029; UI-026 | - | src/, apps/admin, tests/ | docs/test-results/WB-1.2.3.md §3 (AC-1, AC-2 pass: BE-T-084, UI-T-027) | IMPLEMENTED 2026-11-30 07:47 |
| REQ-014 | PH-1 | WB-1.2.3, WB-1.2.4 | TS-011 | BE-030; UI-027 | SEC-UI-002 | src/, apps/admin, tests/ | docs/test-results/WB-1.2.3.md §3 (AC-1 pass: BE-T-085, UI-T-028); WB-1.2.4: docs/test-results/WB-1.2.4.md §3 (MilestoneJourneyTests `Acceptance4_AMaintenanceNotice_IsShownToEveryCompanyAdminAtSignInUntilDismissed`, demo steps 21, 22) | IMPLEMENTED 2026-11-30 07:47 |
| REQ-015 | PH-1 | WB-1.2.3 | TS-011 | BE-031; UI-028 | - | src/, apps/admin, tests/ | WB-1.2.3 part: docs/test-results/WB-1.2.3.md §3 (BE-T-086, UI-T-029; AC-1 not run: products not built) | IMPLEMENTED 2026-12-12 14:20 |
| REQ-016 | PH-1 | WB-1.2.3 | TS-011 | BE-032; UI-029 | SEC-007, SEC-BE-012 | src/, apps/admin, tests/ | WB-1.2.3 part: docs/test-results/WB-1.2.3.md §3 (AC-1 pass: BE-T-087, UI-T-030; AC-2 not run: staff bank details not built) | IN-PROGRESS 2026-11-30 07:47 |
| REQ-017 | PH-1 | WB-1.2.3 | TS-011 | BE-034; UI-031 | SEC-005, SEC-BE-015 | src/, apps/admin, tests/ | docs/test-results/WB-1.2.3.md §3 (AC-1 pass: BE-T-089, BE-T-133, UI-T-032) | IMPLEMENTED 2026-11-30 07:47 |
| REQ-018 | backlog | - | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-019 | PH-3 | WB-3.4.4 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-020 | PH-1 | WB-1.3.1, WB-1.3.2 | TS-013 | BE-039, BE-040, BE-041, BE-042; UI-036, UI-037, UI-038, UI-039 | - | src/, apps/admin, tests/ | WB-1.3.1 part: docs/test-results/WB-1.3.1.md; WB-1.3.2 part: docs/test-results/WB-1.3.2.md §3 | IMPLEMENTED 2026-12-06 00:03 |
| REQ-021 | PH-1 | WB-1.3.2 | TS-014 | BE-043; UI-040 | - | - | WB-1.3.2 part: docs/test-results/WB-1.3.2.md §3 | IMPLEMENTED 2026-12-06 00:03 |
| REQ-022 | PH-1 | WB-1.3.3 | TS-015 | BE-046, BE-047, BE-048; UI-041, UI-042 | SEC-BE-014, SEC-BE-018, SEC-UI-008 | src/, apps/admin | BE-T-101, 102, 103, 146, 147, 149; UI-T-042, 043, 072; docs/test-results/WB-1.3.3.md §3 | IMPLEMENTED 2026-12-06 03:30 |
| REQ-023 | PH-1 | WB-1.4.1 | TS-016 | BE-050, BE-068, BE-069; UI-044, UI-045, UI-064 | SEC-BE-021, SEC-UI-009 | - | - | IN-PROGRESS 2026-12-12 14:20 |
| REQ-024 | PH-1 | WB-1.4.2 | TS-017 | BE-051, BE-052, BE-053, BE-055; UI-046, UI-049 | SEC-BE-009, SEC-BE-019, SEC-UI-009 | - | - | NEW 2026-11-14 10:25 |
| REQ-025 | PH-1 | WB-1.4.2 | TS-017 | BE-052; UI-047 | SEC-BE-009, SEC-BE-019 | - | - | NEW 2026-11-14 10:25 |
| REQ-026 | PH-1 | WB-1.4.2 (+ approval-notification follow-up, CHG-103) | TS-017 (MS-1.4 steps 6, 6a, 9), TS-009 | BE-054; UI-022, UI-047, UI-048 | SEC-BE-006, SEC-BE-020 | - | AC-3 (notifications): BE-T-157, UI-T-086 | IMPLEMENTED 2026-12-07 23:30 |
| REQ-027 | PH-1 | WB-1.4.3 | TS-019 | BE-059, BE-060; UI-053 | SEC-BE-022 | - | - | IMPLEMENTED 2026-12-12 09:14 |
| REQ-028 | PH-1 | WB-1.4.3 | TS-019 | BE-060; UI-054 | SEC-BE-022 | - | - | IMPLEMENTED 2026-12-12 09:14 |
| REQ-029 | PH-1 | WB-1.4.3 | TS-019 | BE-061; UI-055 | SEC-BE-021 | - | - | IMPLEMENTED 2026-12-12 13:50 |
| REQ-030 | backlog | - | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-031 | PH-1 | WB-1.4.3 | TS-018 | BE-056, BE-058; UI-050, UI-052 | SEC-BE-019 | - | - | IMPLEMENTED 2026-12-12 09:14 |
| REQ-032 | PH-1 | WB-1.4.2 | TS-017 | BE-051, BE-053, BE-055; UI-046, UI-049 | SEC-BE-019 | - | - | NEW 2026-11-14 10:25 |
| REQ-033 | PH-1 | WB-1.4.2 | TS-017 | BE-052, BE-055; UI-047, UI-049 | SEC-BE-019 | - | - | NEW 2026-11-14 10:25 |
| REQ-034 | PH-2 | WB-2.4.1 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-035 | PH-2 | WB-2.4.1 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-036 | backlog | - | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-037 | PH-1 | WB-1.4.3 | TS-018, TS-019 | BE-057, BE-058, BE-059; UI-051, UI-052, UI-053 | SEC-BE-019, SEC-BE-020 | - | - | IMPLEMENTED 2026-12-12 09:14 |
| REQ-038 | PH-2 | WB-2.1.1, WB-2.1.5 | TS-025, TS-029 | BE-071, BE-072, BE-073, BE-081; UI-065, UI-066, UI-067, UI-073 | SEC-BE-020, SEC-BE-023, SEC-UI-010 | - | BE-T-166 to BE-T-172, BE-T-194; UI-T-087 to UI-T-090, UI-T-098 | IMPLEMENTED 2026-12-16 11:30 |
| REQ-039 | PH-2 | WB-2.1.3, WB-2.1.5 | TS-027, TS-029 | BE-076, BE-077, BE-081; UI-069, UI-073 | SEC-BE-023, SEC-BE-024, SEC-BE-025, SEC-UI-010 | - | BE-T-179 to BE-T-185, BE-T-194; UI-T-093, UI-T-094, UI-T-098 | IMPLEMENTED 2026-12-16 11:30 |
| REQ-040 | PH-2 | WB-2.1.4, WB-2.1.5 | TS-028, TS-029 | BE-078, BE-079, BE-080, BE-081; UI-070, UI-071, UI-072, UI-073 | SEC-BE-023, SEC-BE-024, SEC-BE-025, SEC-UI-010 | - | BE-T-186 to BE-T-194; UI-T-095 to UI-T-098 | IMPLEMENTED 2026-12-16 11:30 |
| REQ-041 | PH-2 | WB-2.2.1, WB-2.2.5 | TS-030, TS-034 | BE-082, BE-083, BE-084, BE-085, BE-094; UI-074, UI-075, UI-076, UI-077, UI-084 | SEC-BE-026, SEC-BE-027, SEC-UI-011 | - | BE-T-195 to BE-T-203, BE-T-225; UI-T-099 to UI-T-102, UI-T-110 | NEW 2026-11-14 10:25 |
| REQ-042 | PH-2 | WB-2.2.1, WB-2.2.2, WB-2.2.5 | TS-030, TS-031, TS-034 | BE-084, BE-086, BE-087, BE-094; UI-075, UI-076, UI-077, UI-078, UI-084 | SEC-BE-027, SEC-BE-028, SEC-UI-011 | - | BE-T-199, BE-T-204 to BE-T-209, BE-T-225; UI-T-100, UI-T-103, UI-T-104, UI-T-110 | NEW 2026-11-14 10:25 |
| REQ-043 | PH-2 | WB-2.2.1, WB-2.2.5 | TS-030, TS-034 | BE-082, BE-084, BE-094; UI-076, UI-084 | SEC-BE-027 | - | BE-T-200, BE-T-225; UI-T-100, UI-T-110 | NEW 2026-11-14 10:25 |
| REQ-044 | PH-2 | WB-2.2.3, WB-2.2.5 | TS-032, TS-034 | BE-088, BE-089, BE-094; UI-079, UI-080, UI-084 | SEC-BE-026, SEC-BE-027, SEC-UI-011 | - | BE-T-210 to BE-T-215, BE-T-225; UI-T-105, UI-T-106, UI-T-110 | NEW 2026-11-14 10:25 |
| REQ-045 | PH-2 | WB-2.2.4, WB-2.2.5 | TS-033, TS-034 | BE-091, BE-093, BE-094; UI-081, UI-083, UI-084 | SEC-BE-026, SEC-BE-027, SEC-UI-011 | - | BE-T-218 to BE-T-220, BE-T-223, BE-T-225; UI-T-107, UI-T-109, UI-T-110 | NEW 2026-11-14 10:25 |
| REQ-046 | PH-2 | WB-2.3.2 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-047 | backlog | - | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-048 | PH-2 | WB-2.3.1 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-049 | PH-3 | WB-3.1.1 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-050 | PH-2 | WB-2.3.4 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-051 | PH-3 | WB-3.3.4 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-052 | PH-2 | WB-2.3.3 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-053 | backlog | - | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-054 | PH-3 | WB-3.3.1 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-055 | PH-3 | WB-3.3.2 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-056 | PH-3 | WB-3.3.3 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-057 | PH-3 | WB-3.1.4 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-058 | backlog | - | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-059 | PH-1 | WB-1.3.1 | TS-012 | BE-036, BE-038; UI-033, UI-035 | SEC-BE-012, SEC-BE-017 | src/, apps/admin, tests/ | WB-1.3.1 part: docs/test-results/WB-1.3.1.md | IMPLEMENTED 2026-12-05 20:31 |
| REQ-060 | PH-1 | WB-1.3.1 | TS-012 | BE-037; UI-034 | SEC-007, SEC-BE-012, SEC-BE-017, SEC-UI-008 | src/, apps/admin, tests/ | WB-1.3.1 part: docs/test-results/WB-1.3.1.md | IMPLEMENTED 2026-12-05 21:29 |
| REQ-061 | PH-5 | WB-5.2.4 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-062 | PH-1 | WB-1.3.2, WB-1.3.3 | TS-014 | BE-044, BE-062, BE-066; UI-040, UI-058 | SEC-005 | - | WB-1.3.2 and WB-1.3.3 parts: docs/test-results/WB-1.3.2.md §3, WB-1.3.3.md §3 | IMPLEMENTED 2026-12-12 14:20 |
| REQ-063 | PH-3 | WB-3.4.2 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-064 | PH-3 | WB-3.4.3 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-065 | PH-3 | WB-3.4.4 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-066 | PH-3 | WB-3.4.1 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-067 | backlog | - | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-068 | PH-2 | WB-2.4.2 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-069 | PH-2 | WB-2.4.3 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-070 | PH-2 | WB-2.4.4 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-071 | PH-3 | WB-3.1.2 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-072 | PH-4 | WB-4.1.1, WB-4.3.3 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-073 | PH-3 | WB-3.2.1 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-074 | PH-3 | WB-3.2.2 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-075 | PH-3 | WB-3.2.3 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-076 | PH-3 | WB-3.2.4 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-077 | backlog | - | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-078 | PH-3 | WB-3.1.3 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-079 | PH-2 | WB-2.1.2, WB-2.1.3, WB-2.1.4, WB-2.1.5 | TS-026, TS-027, TS-028, TS-029 | BE-074, BE-075, BE-076, BE-078, BE-081; UI-066, UI-068, UI-070, UI-073 | SEC-BE-023, SEC-BE-025, SEC-UI-010 | - | BE-T-173 to BE-T-178, BE-T-181, BE-T-188, BE-T-194; UI-T-091, UI-T-092, UI-T-095, UI-T-098 | IMPLEMENTED 2026-12-16 11:30 |
| REQ-080 | PH-2 | WB-2.4.4 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-081 | PH-3 | WB-3.1.4 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-082 | backlog | - | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-083 | PH-1 | WB-1.4.1 | TS-016 | BE-031, BE-050; UI-045 | SEC-BE-021 | - | - | IMPLEMENTED 2026-12-06 21:20 (WB-1.4.1, docs/test-results/WB-1.4.1.md) |
| REQ-084 | PH-1 | WB-1.4.1 | TS-016, TS-019 | BE-050, BE-062, BE-068; UI-045, UI-059, UI-064 | SEC-BE-021 | - | - | IMPLEMENTED 2026-12-06 21:20 (WB-1.4.1, docs/test-results/WB-1.4.1.md) |
| REQ-085 | PH-1 | WB-1.1.4, WB-1.3.2, WB-1.3.3; PH-2 part (sales place of supply): WB-2.2.1 | TS-005, TS-013, TS-014, TS-030 | BE-016, BE-019, BE-042, BE-045, BE-083, BE-084; UI-016, UI-039, UI-074, UI-076 (PH-2 part: BE-T-198, BE-T-202, UI-T-100) | SEC-BE-007, SEC-BE-027 | - | WB-1.3.2 and WB-1.3.3 parts: docs/test-results/WB-1.3.2.md §3, WB-1.3.3.md §3 | IN-PROGRESS 2026-12-06 03:30 |
| REQ-086 | PH-3 | WB-3.4.1 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-087 | PH-3 | WB-3.4.1 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-088 | PH-2 | WB-2.2.4, WB-2.2.5 | TS-033, TS-034 | BE-092, BE-094; UI-082, UI-084 | SEC-BE-026, SEC-UI-011 | - | BE-T-218, BE-T-221, BE-T-222, BE-T-225; UI-T-108, UI-T-110 | NEW 2026-11-14 10:25 |
| REQ-089 | backlog | - | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-090 | PH-4 | WB-4.1.2, WB-4.2.4 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-091 | backlog | - | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-092 | PH-4 | WB-4.1.1, WB-4.2.2 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-093 | PH-4 | WB-4.2.2 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-094 | backlog | - | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-095 | PH-4 | WB-4.1.3, WB-4.2.3 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-096 | PH-4 | WB-4.1.4, WB-4.2.3 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-097 | PH-4 | WB-4.2.4 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-098 | PH-4 | WB-4.1.2, WB-4.2.4 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-099 | PH-4 | WB-4.2.1, WB-4.3.3 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-100 | PH-4 | WB-4.1.1, WB-4.1.2 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-101 | PH-4 | WB-4.1.3 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-102 | PH-4 | WB-4.1.4 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-103 | PH-4 | WB-4.3.1 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-104 | PH-4 | WB-4.3.2 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-105 | PH-4 | WB-4.2.1, WB-4.4.3 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-106 | PH-4 | WB-4.4.2, WB-4.2.4 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-107 | PH-4 | WB-4.2.5, WB-4.4.3 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-108 | backlog | - | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-109 | PH-4 | WB-4.3.4 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-110 | PH-4 | WB-4.3.4, WB-4.1.2 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-111 | backlog | - | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-112 | PH-4 | WB-4.4.1 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-113 | backlog | - | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-114 | PH-5 | WB-5.1.1 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-115 | PH-5 | WB-5.1.2 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-116 | PH-5 | WB-5.1.3 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-117 | PH-5 | WB-5.2.1 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-118 | backlog | - | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-119 | PH-5 | WB-5.1.4 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-120 | PH-4 | WB-4.4.4 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-121 | PH-5 | WB-5.2.3 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-122 | PH-5 | WB-5.2.2 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-123 | PH-1 | WB-1.2.2 | TS-009 | BE-026; UI-022 | SEC-BE-016 | - | WB-1.2.2 part: docs/test-results/WB-1.2.2.md §3 (AC-1: UI-T-023, BE-T-128; AC-2: BE-T-081) | IN-PROGRESS 2026-11-29 21:43 |
| REQ-124 | PH-5 | WB-5.2.4 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-125 | PH-5 | WB-5.2.4, WB-5.3.3 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-126 | PH-1 | WB-1.4.1 | TS-003, TS-016 | BE-015, BE-050, BE-069, BE-070; UI-012, UI-045 | SEC-BE-013, SEC-BE-021 | - | - | IN-PROGRESS 2026-12-12 14:20 |
| REQ-127 | backlog | - | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-128 | PH-4 | WB-4.1.2, WB-4.2.3 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-129 | PH-5 | WB-5.2.4 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-130 | PH-5 | WB-5.2.4 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-131 | backlog | - | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-132 | PH-6 | WB-6.1.2 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-133 | PH-6 | WB-6.1.3 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-134 | PH-6 | WB-6.1.4 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-135 | PH-6 | WB-6.2.1, WB-6.2.3 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-136 | PH-6 | WB-6.2.2, WB-6.2.3 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-137 | PH-6 | WB-6.2.4 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-138 | PH-6 | WB-6.1.3 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-139 | PH-6 | WB-6.3.1 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-140 | PH-6 | WB-6.3.2 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-141 | PH-6 | WB-6.3.3 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-142 | PH-6 | WB-6.3.3 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-143 | PH-6 | WB-6.2.4 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-144 | PH-6 | WB-6.3.3 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-145 | PH-6 | WB-6.3.4 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-146 | PH-2 | WB-2.2.1, WB-2.2.2, WB-2.2.3, WB-2.2.5 | TS-030, TS-032, TS-034 | BE-084, BE-090, BE-094; UI-076, UI-080, UI-084 | SEC-BE-026, SEC-BE-029 | - | BE-T-201, BE-T-216, BE-T-217, BE-T-225; UI-T-106, UI-T-110 | NEW 2026-11-14 10:25 |
| REQ-147 | PH-6 | WB-6.2.3 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-148 | PH-1 | WB-1.3.0 | TS-024 | UI-060, UI-061, UI-063 | SEC-UI-007 | apps/admin | docs/test-results/WB-1.3.0.md §3: AC-1, AC-2 src/shared/theme.test.tsx (UI-T-062), e2e/theme.spec.ts (chosen Light theme stays after a reload); AC-3 e2e/theme.spec.ts (UI-T-066), src/design-system.test.ts (UI-T-061) | IMPLEMENTED 2026-12-05 15:58 |
| REQ-149 | PH-1 | WB-1.3.0 | TS-024 | UI-062, UI-063 | - | apps/admin | docs/test-results/WB-1.3.0.md §3: AC-1, AC-2 src/shared/required-fields.test.tsx (UI-T-064), e2e/theme.spec.ts (UI-T-066); AC-3 required-fields.test.tsx (UI-T-065); AC-4 e2e/theme.spec.ts (asterisk and accessible name) | IMPLEMENTED 2026-12-05 15:58 |
| REQ-DOC-001 | all | close-out of each phase | - | - | - | - | - | NEW 2026-11-14 10:20 |
| REQ-NFR-001 | PH-1 | WB-1.1.1, WB-1.1.5, WB-1.2.4 | TS-001, TS-007, TS-020 | BE-002, BE-003, BE-020, BE-035, BE-049, BE-063 | SEC-003, SEC-004 | src/, apps/admin, tests/ | WB-1.1.5 part: docs/test-results/WB-1.1.5.md §1; WB-1.2.4: docs/test-results/WB-1.2.4.md §3 (cross-tenant and mobile-readiness suites in the full run) | IN-PROGRESS 2026-11-29 08:50 |
| REQ-NFR-002 | PH-1 | WB-1.1.2 | TS-002 | BE-007, BE-008; UI-004 | SEC-BE-001, SEC-BE-002, SEC-BE-003, SEC-BE-004, SEC-005 | src/, apps/admin | docs/test-results/WB-1.1.2.md §4 (SEC-005 completes later) | IMPLEMENTED 2026-12-12 14:20 |
| REQ-NFR-003 | PH-5 | WB-5.3.1 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-NFR-004 | PH-1 | WB-1.1.1 | TS-001 | UI-001, UI-019 | - | src/, apps/admin, tests/ | WB-1.1.5 part: docs/test-results/WB-1.1.5.md §1 | IN-PROGRESS 2026-12-05 15:58 |
| REQ-NFR-005 | PH-1 | WB-1.1.3, WB-1.2.1, WB-1.2.4 | TS-004, TS-021, TS-023 | BE-002, BE-014; UI-013, BE-064, BE-067, UI-057 | SEC-005, SEC-BE-009 | src/, apps/admin, ops/db | WB-1.1.3 part: docs/test-results/WB-1.1.3.md §4; WB-1.2.1 part: docs/test-results/WB-1.2.1.md §3 (SEC-BE-009: BE-T-123, BE-T-124; plan price change recorded: `Update_OfAPrice_IsInTheAuditTrailWithOldAndNewValueAndActor`); WB-1.2.4: docs/test-results/WB-1.2.4.md §3 (BE-T-134, UI-T-060) | IN-PROGRESS 2026-11-29 01:50 |
| REQ-NFR-006 | PH-5 | WB-5.2.4, WB-5.3.4 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-NFR-007 | PH-2 | WB-2.2.2 | TS-031 (step 9), OQ-65 to OQ-99 (CA items) | BE-086 | SEC-BE-027 | - | manual: CA confirmation recorded in docs/CHANGELOG.md before WB-2.2.2 closes | NEW 2026-11-14 10:25 |
| REQ-NFR-008 | PH-1 | WB-1.3.1 | TS-012 | BE-032, BE-037; UI-034 | SEC-007, SEC-BE-012, SEC-BE-017, SEC-UI-008 | src/, apps/admin, tests/ | WB-1.3.1 part: docs/test-results/WB-1.3.1.md | IN-PROGRESS 2026-12-05 20:31 |
| REQ-NFR-009 | PH-1 | WB-1.1.1, WB-1.1.5 | TS-001, TS-002, TS-003, TS-007 | BE-004, BE-005, BE-008, BE-009, BE-020; UI-002 | SEC-BE-010 | src/, apps/admin, tests/ | WB-1.1.5 part: docs/test-results/WB-1.1.5.md §1 | IN-PROGRESS 2026-11-29 08:50 |
| REQ-NFR-010 | PH-5 | WB-5.3.2 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-NFR-011 | PH-1 | WB-1.1.1 | TS-001 | BE-001, BE-004, BE-006; UI-001 | SEC-001 | - | - | NEW 2026-11-14 10:25 |
| REQ-NFR-012 | PH-6 | WB-6.1.1, WB-6.3.5 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-NFR-013 | PH-6 | WB-6.3.4 | - | - | - | - | - | NEW 2026-11-14 10:25 |
| REQ-NFR-014 | PH-4 | WB-4.2.5 | - | - | - | - | - | NEW 2026-11-14 10:25 |
