# WB-2.2.1 test results (2026-12-17)

Tree: branch `feature/ms-2.2-sales`, uncommitted, base 93d8f30. Verdict: **PASS**. No product defect found. Git state not changed; no product code changed.

## 1. Runs
| Check | Result |
|-------|--------|
| `dotnet build Kalgee.sln -warnaserror --no-incremental` | PASS: 0 warnings, 0 errors |
| `dotnet format Kalgee.sln --verify-no-changes` | PASS |
| Unit tests | PASS: 417 passed; 418 after the one added test (section 4) |
| Architecture tests | PASS: 13 passed |
| Integration tests, full run | 676 tests: 669 passed, **7 failed**, 0 skipped (1 h 9 min). All 7 were Npgsql connect timeouts in test setup, before the test body ran (section 5) |
| Integration rerun of the 5 classes with those failures, alone | PASS: 29 of 29. So all 676 tests passed at least once |
| `dotnet test Kalgee.sln --filter "Batch=WB-2.2.1"` | PASS: 20 unit + 22 integration, 0 failed, 0 skipped (the architecture project has no batch trait) |
| admin `npm run lint`, `npm run typecheck` | PASS (lint repeated with the new live spec) |
| admin `npm test -- --run --coverage` | PASS: 601 tests in 55 files |
| admin `npm run e2e` (whole mocked suite) | PASS: 175 of 175, including `@WB-2.2.1` in light and dark at 375 and 1280 px with axe |
| Live journey, real API and admin (section 3) | PASS: 1 of 1, Chrome |

## 2. Coverage
| Area | Measured | Target |
|------|----------|--------|
| `Kalgee.Domain` lines | 97.2% (2297/2363) | 80% MET |
| `Kalgee.Application` lines | 96.3% (13237/13744) | 80% MET |
| Branches of `Gstin`, `FefoAllocator`, `PermissionSet`, `TaxCalculator`, `SalesTotals`, `SalesPlaceOfSupply`, `InvoiceTypeRule`, `MrpRule`, `SalesInvoiceRules`, the MS-2.1 classes, `ComplianceRules`, `ExpiryThresholds`, `PriceSummary`, `Barcode` | 100% | 100% MET (`FefoAllocator` was 27 of 28 before the added test) |
| Admin (no numeric target) | statements 90.71%, branches 82.93%, functions 89.96%, lines 93.72%; `features/sales` 91.08 / 85.87 / 90.65 / 93.33 | - |

Backend figures merge the unit, architecture and integration cobertura files. Info only: Infrastructure 90.1%, Api 91.6%.

## 3. Live journey
New spec `apps/admin/e2e-live/sales.live.spec.ts`. Stack: compose project `kalgeeverify221` (ports 55432, 51025, 58025), API on 5155, admin dev server on 5183, generated credentials, Super Admin seeded from environment variables. Containers, volume and network removed afterwards; the developer's `kalgee-dev` containers were not touched.

Covered through the screens: plan with `Customers` and `Sales invoices`, company and admin, unit, tax default, category, product with barcode, two batches (the earlier expiry entered second); walk-in cash bill by two scans (one line of 2, earlier batch, CGST + SGST, ₹224.00, `INV/2627/00001`, stock 15 to 13); B2B credit invoice with quick-added Maharashtra customer (B2B suggested, IGST); 20 units refused with `Not enough stock of Masala Mix 300 g: 13 available, 20 requested.`; 5 units split over both batches (₹560.00, `INV/2627/00002`, so the refusal used no number; stock 8); cancel with reason (stock 13); invoice list, customer list and customer form. axe (WCAG 2.2 A/AA) on 10 states: 0 violations. No 5xx response.

The first live attempt failed on my own assertion (it expected the refusal text without the final period); corrected, and the whole journey was repeated on a fresh database.

## 4. Acceptance criteria
| Criterion (requirement.md order) | Result | Asserted by |
|----------------------------------|--------|-------------|
| 1 FEFO pre-selects the 10 Jan batch (REQ-041 AC 1) | PASS | BE-T-196, UI-T-100, live |
| 2 Expired batch skipped; pinned expired batch refused | PASS | BE-T-195, BE-T-196 |
| 3 Stock short refused with message, nothing saved (REQ-041 AC 2) | PASS | BE-T-197, UI-T-100, live |
| 4 IGST for Maharashtra, CGST + SGST for Gujarat (REQ-041 AC 3, REQ-085 AC 2) | PASS | BE-T-198, UI-T-100, live |
| 5 B2B suggested, changeable, kept (REQ-042 AC 1) | PASS | BE-T-199, UI-T-100, live (suggestion and saved type) |
| 6 First invoice of the next year is `00001` (REQ-043 AC 1) | PASS | BE-T-200 |
| 7 Prefix of 6 characters refused (REQ-043 AC 2) | PASS | BE-T-200 |
| 8 Saved invoice keeps its tax rate | PASS | BE-T-198 |
| 9 Same request key twice: one invoice, one set of movements (REQ-146 AC 2) | PASS | BE-T-201 |
| 10 Two parallel invoices for the last 3 units: one saved, stock 1 | PASS | BE-T-197 (25 rounds) |
| 11 Another company gets "not found" for invoice, customer, batch | PASS | BE-T-203, BE-T-202, cross-tenant suite |

Scenarios: BE-T-195 to BE-T-203 each have tests with `[Trait("Batch","WB-2.2.1")]` and pass. UI-T-099 to UI-T-102 are in `features/sales/sales.test.tsx` and pass. The contract test (`OpenApiContractTests`) passed in the full run. REQ-041, REQ-042, REQ-043 and REQ-146 also have later batches, so none is completed by this batch. Tests are named by BE-T and UI-T id (project convention), not `REQ-nnn AC-n`; this table is the mapping.

Added by this check: `SalesRulesTests.Fefo_KeepsStockWithoutAnExpiryDate_WhenSelling` (sales allocation of a batch with no expiry date was untested) and the live spec of section 3.

## 5. Observations (none blocks the batch)
- The 7 timeouts: `AuditAndConcurrencyTests` 1, `SecurityHeadersTests` 2, `SecretStoreTests` 2, `PhaseGateTests` 1, `OffboardingTests` 1. The other checks (e2e, vitest, live stack) ran on the same computer during the suite, which probably added to the load.
- `run/run.json` still says phase PH-1; it is regenerated at phase close-out.

## 6. Security, run kit, smoke
| Check | Result |
|-------|--------|
| `npm audit --omit=dev` (admin) | PASS: 0 vulnerabilities. `apps/storefront` holds only a README |
| `dotnet list package --vulnerable --include-transitive` | PASS: none |
| `run/secret-scan.ps1` | PASS: nothing found |
| Semgrep | NOT RUN (`pip install semgrep`) |
| osv-scanner | NOT RUN (`winget install Google.OSVScanner`) |
| gitleaks | NOT RUN (`winget install Gitleaks.Gitleaks`) |
| SEC-BE-026, SEC-BE-027, SEC-UI-011 (this batch's parts) | PASS through BE-T-195 to BE-T-203 and UI-T-100, UI-T-101; review checks are the reviewer's |
| `make-run-kit.ps1 -CheckOnly`, `run/start.ps1 -DryRun` | PASS: manifest valid, API and admin listed with health URLs, ports 5432, 5000, 5173 without clashes |
| Smoke | PENDING for the developer (apps were not running): `start.cmd`, then `smoke.cmd` |
| Terraform, mobile | Not applicable |

Manual checks for this batch: none. The CA review of the invoice layout and the CA items in `requirement.md` are due before WB-2.2.2 closes.
