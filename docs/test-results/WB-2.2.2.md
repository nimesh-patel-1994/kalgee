# WB-2.2.2 test results (2026-12-17)

Tree: branch `feature/ms-2.2-sales`, uncommitted, base 93d8f30. Verdict: **FAIL** (one product defect, section 4). All automated Done-when checks pass and every testable acceptance criterion passes; the CA review is MANUAL PENDING. No product code and no git state changed.

## 1. Runs
| Check | Result |
|-------|--------|
| `dotnet build Kalgee.sln -warnaserror --no-incremental` | PASS: 0 warnings, 0 errors |
| `dotnet format Kalgee.sln --verify-no-changes` | PASS (repeated after the added test) |
| Unit tests | PASS: 424 in the full run; 425 with the one added test |
| Architecture tests | PASS: 13 |
| Integration tests, full run | 683 tests: 680 passed, **3 failed**, 0 skipped (1 h 5 min) |
| Rerun of the 3 classes with those failures, alone | PASS: 13 of 13, so every test passed at least once |
| `dotnet test Kalgee.sln --filter "Batch=WB-2.2.2"` | PASS: 6 unit + 7 integration, 0 failed, 0 skipped (before the added test) |
| admin `npm run lint`, `npm run typecheck` | PASS |
| admin `npm test -- --run --coverage` | PASS: 611 of 611 in 56 files, on the second run (see below) |
| admin `npm run e2e` (whole mocked suite) | PASS: 179 of 179, including `@WB-2.2.2` light and dark at 375 and 1280 px with axe |
| Live journey, real API and admin (section 3) | PASS: 1 of 1, Chrome |

Failures of the full backend run, all passing alone: `PlatformAuditTests.ActorAndDateRange_NarrowTheList` and `OffboardingLoginAsTests.ALoginAsSessionTheRevocationMissed_IsRefused(deleted: False)` (Npgsql timeout during test setup); `GlobalCategoryTests.ParallelCreatesOfOneName_MakeOneCategory` (two of four parallel requests answered 504 under load). None is in this batch's code.

First vitest run: 10 "Timeout waiting for worker to respond" errors, only 46 of 56 files ran. The second run was clean; treated as load on the computer.

`billing.spec.ts:34` (earlier axe contrast flake): passed at 375 and 1280 px, did not recur.

## 2. Coverage
| Area | Measured | Target |
|------|----------|--------|
| `Kalgee.Domain` lines | 97.2% (2342/2409) | 80% MET |
| `Kalgee.Application` lines | 96.2% (13576/14107) | 80% MET |
| 100% branch classes present so far (`Gstin`, `FefoAllocator`, `PermissionSet`, `TaxCalculator`, `ComplianceRules`, `ExpiryThresholds`, `PriceSummary`, `Barcode`, `SalesTotals`, `SalesPlaceOfSupply`, `InvoiceTypeRule`, `MrpRule`, `SalesInvoiceRules`, `ShareMessage`) | 100% | MET (`ShareMessage` confirmed with the unit suite after the added test) |
| Admin (no numeric target) | statements 90.81%, branches 83.11%, functions 90.09%, lines 93.76%; `features/sales` 91.88 / 86.78 / 91.2 / 93.84 | - |

Info only: Infrastructure 85.1% (`SalesDocumentPdfRenderer` 92.4%), Api 88.4%.

## 3. Live journey
`apps/admin/e2e-live/sales.live.spec.ts`, extended. Throwaway compose project `kalgeeverify222` (ports 55432, 51025, 58025), API on 5155, admin on 5183, generated credentials, no user-secrets. Containers, volume and network removed; `kalgee-dev` not touched.

Covered through the screens, after the WB-2.2.1 steps: logo upload, bank details, UPI ID and terms; transport details on the credit invoice; Print (download and new tab), Download A4, Download thermal; link, WhatsApp, SMS and email shares, each opened with no session (200, `application/pdf`, `inline`, `no-store`, `noindex`, `no-referrer`, CSP `default-src 'none'; frame-ancestors 'none'`); the WhatsApp address was recorded, not opened; the mail in Mailpit has the expected subject, sender name, reply-to, link and no attachment; revoke of the link and the mailed link (404, "This link is no longer valid.", no invoice data) while the others still open; open count; a shared link after cancel. axe on the new states: 0 violations. No 5xx.

Real browser display: in visible Chrome and Edge the shared link shows the PDF in the built-in viewer under those headers. A revoked link shows the problem JSON as plain text. The only console entries were a 401 for a secondary request on the shared page (not identified; the document displayed) and the expected 404.

Samples for the CA (dummy data, inter-state B2B with transport, bank and UPI QR):
- `docs/test-results/samples/WB-2.2.2/invoice-a4.pdf`
- `docs/test-results/samples/WB-2.2.2/invoice-thermal.pdf`

The cancelled print was checked: titled "Tax Invoice – Cancelled", no UPI QR.

## 4. Defect
**A wide company logo runs off the page** (`SalesDocumentPdfRenderer.Logo` fixes the height, 40 mm on A4 and 20 mm on the roll, and does not limit the width). Reproduced with a 600 x 100 px logo: A4 page 595 pt wide, logo from 34 to 714 pt; roll 227 pt wide, logo from 11 to 352 pt. A logo wider than about 4.6:1 on A4, or 3.6:1 on thermal, is cut off. No test covers it (BE-T-207 uses 2:1). The reproduction was a temporary test, removed afterwards.

## 5. Acceptance criteria
| Criterion (requirement.md order) | Result | Asserted by |
|----------------------------------|--------|-------------|
| 1 A4, thermal and download show both GSTINs, HSN per line, place of supply, tax totals, amount in words (REQ-042 AC 2) | PASS | BE-T-205, BE-T-206, live samples |
| 2 WhatsApp, SMS, email recipient opens the PDF without sign-in (REQ-042 AC 3) | PASS | BE-T-208, BE-T-209, UI-T-104, live |
| 3 Revoked or expired link: "no longer valid", no data | PASS | BE-T-208 (expiry and revoke), live (revoke) |
| 4 UPI QR with a UPI ID, none without | PASS | BE-T-207 (QR decoded), live |
| 5 Cancelled invoice printed as "Cancelled" | PASS | BE-T-205, live |
| 6 CA confirmation of layout and OQ-86 recorded (REQ-NFR-007 AC 1) | MANUAL PENDING | developer |

Scenarios: BE-T-204 to BE-T-209, UI-T-103 and UI-T-104 exist and pass. REQ-042 has a later batch (WB-2.2.5), so it is not completed here.

Added by this check: `InvoiceDocumentRulesTests.AShortMessage_IsNotCut_AndAControlCharacterInTheNameIsDropped` and the live steps of section 3.

## 6. For the CA review and the developer (none blocks by itself)
- TS-031 step 9 asks for four samples: intra-state B2B, inter-state B2B, walk-in B2C, cancelled. Only the inter-state B2B pair was saved here; print the other three before sending.
- The thermal line reads "3 pcs x 100.00 = 336.00": the result includes tax, so the sum looks wrong to a reader.
- Neither format prints a "tax payable on reverse charge: No" line. Ask the CA whether it is required.
- The logo prints large on A4 (40 mm high).
- A dead link shows raw JSON to the buyer; a small plain page would read better.
- Manual step: send the samples and the OQ-86 numbering note to the CA and record the answer in `docs/CHANGELOG.md`.

## 7. Security, run kit, smoke
| Check | Result |
|-------|--------|
| `npm audit` and `npm audit --omit=dev` (admin) | PASS: 0 vulnerabilities |
| `dotnet list Kalgee.sln package --vulnerable --include-transitive` | PASS: none |
| `run/secret-scan.ps1` | PASS: nothing found |
| Semgrep | NOT RUN (`pip install semgrep`) |
| osv-scanner | NOT RUN (`winget install Google.OSVScanner`) |
| gitleaks | NOT RUN (`winget install Gitleaks.Gitleaks`) |
| SEC-BE-027, SEC-BE-028, SEC-UI-011 (this batch's parts) | PASS through BE-T-205 to BE-T-209, UI-T-103, UI-T-104 and the live headers |
| `make-run-kit.ps1 -CheckOnly`, `run/start.ps1 -DryRun` | PASS: manifest valid, API and admin with health URLs, ports 5432, 5000, 5173 without clashes (`run.json` still says PH-1) |
| Smoke | PENDING for the developer (apps not running): `start.cmd`, then `smoke.cmd` |
| Terraform, mobile, Flutter | Not applicable |

## After the verdict (2026-12-17)

The logo defect is fixed (width and height bounded, wide and tall logo cases added to BE-T-207) and `dotnet test --filter Batch=WB-2.2.2` passed: 7 unit, 9 integration, 0 failed. The thermal line is now marked "(incl. GST)" and all four CA sample types are in `samples/WB-2.2.2/`. The whole suite was not re-run after these two changes. Still open: CA review.
