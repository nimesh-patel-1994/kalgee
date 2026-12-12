# WB-1.4.3 test report (2026-12-12, uncommitted tree on 76f7c2c, CHG-108 to CHG-112)

Verdict: PASS.

| "Done when" step | Result |
|---|---|
| `dotnet test --filter "Batch=WB-1.4.3"` | PASS: 19 passed (8 unit, 11 integration), 0 failed, 0 skipped; BE-T-115 to 119, 160 to 162 and 164 each have a test |
| `dotnet test --filter` BE-T-148, 073, 012, 110 | PASS: 9 passed |
| `npm test -- --run` (apps/admin) | PASS on re-run: 49 files, 502 passed |
| `npm run e2e -- --grep @WB-1.4.3` | PASS on re-run: 5 passed |
| `npm run lint`, `npm run typecheck` | PASS |
| `dotnet list package --vulnerable --include-transitive` | PASS: no vulnerable packages |

The first unit and end-to-end runs failed while other test runs were going on the same machine (`design-system.test.ts`
suite failed after 171 s; the Playwright web server did not start within 120 s). Both passed when run alone.

| Acceptance criterion | Tests | Result |
|---|---|---|
| 1. Latest price 60, average follows quantities | BE-T-115, UI-T-051 | PASS |
| 2. 20 misprinted labels lower stock and are listed as wastage | BE-T-117, UI-T-053 | PASS |
| 3. Low-stock alert appears once | BE-T-118, UI-T-054 | PASS |

## Not covered
- The full integration suite was not run.
- The admin app was verified against mocks only, not against the real API.
- Coverage was not measured. npm audit and Semgrep were not run (not part of this batch check).

## Manual checks for the developer (throwaway database)
1. Add a raw material, stock in 10 at 50 and then 30 at 60: latest price 60, average 57.50.
2. Add a label, stock in 100, record 20 as misprint: stock shows 80 and the wastage report lists the 20.
3. Set a minimum of 10 on a material with 9 in stock, run the daily alert job twice: one low-stock alert.
4. Acknowledge that alert from the list, and check the dashboard widgets.
5. Open the valuation view and check the cost and selling totals against the stock you entered.
6. Sign in as a user without alert permission: the alert widgets are hidden.
