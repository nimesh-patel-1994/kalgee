# Intake: ERPKalagee

> The agreed starting brief (gate G1 passed on 2026-11-14 14:00, based on the already approved requirements and plan in `Initial-Requirement/`).
> `/init-project` reads this file and turns it into the project documents. It is not a project document itself;
> after `/init-project` finishes, `docs/` is the source of truth.

**Source of truth for requirements and plan:** `Initial-Requirement/FeatureListing.md` (v1.5, sections referenced as §n.n) and the delivery plan in `Initial-Requirement/` (README, `Phase-1` to `Phase-6`, milestones and work batches). Do not rewrite them: `/init-project` imports them into `docs/requirements.md` (REQ items with `@PH`/`@WB` tags) and keeps `Initial-Requirement/` as the plan root (`plan_root`) instead of `docs/plan/`.

## 1. Idea and scope
Kalgee (folder `ERPKalagee`): a multi-tenant inventory and ERP platform for small manufacturers/traders in India, with GST compliance. Two web products plus a staff mobile app: an Admin Panel (Super Admin, Company Admin, Company Staff), a per-company eCommerce website, and the Flutter ERP Mobile App (Phase 6).
- In scope (Release 1): everything in `FeatureListing.md` not tagged Release 2 or later, i.e. PH-1 to PH-5 (web system) and PH-6 (ERP Mobile App, §14).
- Out of scope: items tagged Release 2 (including the Flutter customer storefront app, §5.14, a separate app) and Release 3 (portal filing), and §8 of the listing.
- Scale: about 10 companies at launch, 50 to 60 products per company.

## 2. Users and roles
Super Admin (platform), Company Admin (exactly one per company), Company Staff (permissions set by the Company Admin), Customer (storefront only). CA read-only login is Release 2. The ERP Mobile App is for Company Admin and Staff only. See §2 of the listing.

## 3. Concluded requirements
The concluded requirements are `FeatureListing.md` v1.5 and its decision table (§9, rows 1 to 46). Acceptance criteria are in the work batch files of the plan (detailed for PH-1, outline for PH-2 to PH-6). Priorities: all Musts first; delivery order is the plan order.

## 4. Non-functional needs
- Tenant isolation on every table and endpoint (company id, global filter, cross-tenant tests in every integration batch).
- Compliance: India GST (§4.21), DPDP consent and records (§7.1 Release 1 items). Confirm invoice layout and numbering with the CA before WB-2.2.2 closes.
- Responsive web UI; mobile-ready APIs from Phase 1 (§14.4).
- Timeline: 110 work batches, about 22 weeks (web 19 weeks, mobile 3 weeks); start date and holidays not yet given.

## 5. Stack decisions (each layer chosen by the developer)
| Layer | Choice | Why | Alternatives considered |
|-------|--------|-----|-------------------------|
| Backend | .NET (ASP.NET Core) API, EF Core | Decision #40 in the listing | none recorded |
| Web app(s): role + stack | React (Vite, TypeScript): Admin Panel and per-company storefront | Decision #40; Vite and TypeScript from WB-1.1.1 | none recorded |
| Mobile | Flutter (Android first, then iOS) on the Clean Pattern Boilerplate | Decisions #41, #42, #46 | none recorded |
| Database | PostgreSQL | Decision #40 | none recorded |
| Cloud / IaC | Not decided; needed only for PH-5 (release readiness, gate G3) | | |
| Auth | JWT access token with refresh token rotation, own users table (WB-1.1.2) | Plan WB-1.1.2 | none recorded |

## 5b. Technical preferences and architecture decisions
Only what the plan already states is recorded. The rest is to be decided in `/init-project` (Technical preferences step of the `system-design` skill).
| Area | Decision | Source | Why / enforced by |
|------|----------|--------|-------------------|
| Architecture style | .NET clean layers: Api, Application, Domain, Infrastructure | plan (WB-1.1.1) | |
| Patterns (CQRS, mediator, repository, ...) | open | | |
| Principles (OOP, SOLID, DRY) and how they are checked | open | | |
| Data access and queries | EF Core with PostgreSQL migrations | plan (WB-1.1.1) | |
| Migrations and indexing | open (EF Core migrations project) | | |
| UI kit and styling | open; design system with tokens and `DESIGN.md`, Hallmark lint on the shell (WB-1.1.1) | plan | |
| Server state, forms, routing | open | | |
| Cross-cutting (validation, errors, logging, caching) | problem-details error format, structured logging, OpenAPI with a generated TypeScript client | plan (WB-1.1.1) | |
| Mobile | Clean Pattern Boilerplate rules: Clean Architecture feature-first, flutter_bloc, get_it, dio, scaffolding with `jt_flutter_cli`; extend existing features, never regenerate | boilerplate `AGENTS.md` | |

## 6. Design inputs
- Reference designs / URLs: none given.
- Logo file: not provided.
- Primary colour / accent: not provided.
- Light and dark mode, fonts: light theme first, dark mode later if agreed (WB-1.1.1). Fonts open. The storefront is UI-first (WB-4.2.1: every store screen prototyped and frozen before it is wired).

## 7. Environment check results
Checked on 2026-11-14 on this computer:
- Git 2.24.1: present (old; works).
- Node v24.18.1: present.
- Java 17.0.12: present.
- Flutter 3.41.9 (stable): present, but the boilerplate's `pubspec.yaml` requires Flutter >= 3.44.9 and Dart >= 3.12. Needs `flutter upgrade` before PH-6.
- .NET SDK: only 5.0.100 found (end of life). A current .NET SDK is needed before WB-1.1.1.
- Docker: MISSING. `start.cmd` in WB-1.1.1 starts PostgreSQL in Docker. Install Docker Desktop, or choose a local PostgreSQL install.
- PostgreSQL (psql): MISSING (not needed if Docker is used).
- Android SDK platform-tools (adb): not on PATH. Needed for the PH-6 Android build and emulator.
- No decision taken yet on any of these gaps.

## 8. Open questions and risks
- Start date and holidays for the dated timeline (`delivery.json`).
- Usage plan and the account's project share (`budget.project_share_pct`).
- Technical preferences (section 5b open rows).
- Install the .NET SDK, Docker (or PostgreSQL), upgrade Flutter, set up the Android SDK.
- Plan root is `Initial-Requirement/`, not `docs/plan/`; the toolkit's default is 2 to 4 phases but this plan has 6 phases (set `phases_max` accordingly).
- Hosting and cloud provider (needed before PH-5, MS-5.3).
- Offline invoice numbering for the mobile app must be agreed with the CA (WB-2.2.2).
- iOS build needs an Apple developer account and a Mac; push notifications need a Firebase project.
- PH-1 points (111) are an estimate; WB-1.1.1 to WB-1.1.3 are the calibration batches.
