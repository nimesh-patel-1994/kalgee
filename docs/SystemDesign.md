---
project: ERPKalagee
cloud: none          # hosting not decided yet (decision needed before PH-5 / MS-5.3, gate G3); see SD-010
iac: none            # set to terraform (or bicep) together with the provider
backend: dotnet
frontend:
  - { stack: react, role: admin, path: apps/admin }
  - { stack: react, role: storefront, path: apps/storefront }
mobile: flutter
mobile_platforms: [android, ios]   # Android first; iOS needs an Apple developer account and a Mac (SD-011)
database: postgresql
auth: jwt            # own users table, JWT access token + rotating refresh token (WB-1.1.2)
ci: github-actions   # the repository is on GitHub
preferences:
  architecture_style: clean-layers        # Api, Application, Domain, Infrastructure
  patterns: [application-services, repository-via-efcore]   # no CQRS, no mediator
  principles: [solid, dry, kiss]
  data_access: efcore
  migrations: efcore-migrations
  multi_tenancy: shared-db-company-id-global-filter
  ui_kit: shadcn-ui-tailwind              # suggested, to be approved at G2
  server_state: tanstack-query            # suggested
  forms: react-hook-form-zod              # suggested
  routing: react-router                   # suggested
  api_style: rest-openapi-versioned
  mobile_architecture: clean-feature-first-bloc   # from the Clean Pattern Boilerplate
stack_profiles: [stack-dotnet, stack-react, stack-postgresql, stack-flutter]
mcp_servers: []
---

# System Design — ERPKalagee (product name: Kalgee)

> Project-level decisions that rarely change. The YAML header above is machine-read by every
> builder, reviewer and tester agent. Per-feature detail belongs in `tech-spec.md`.
> Status tags: `ID [STATUS YYYY-MM-DD HH:MM]`. Requirements: `docs/requirements.md` (from `Initial-Requirement/FeatureListing.md` v1.5).

## 1. Architecture overview
A **multi-tenant modular monolith**: one .NET API serving three clients, one PostgreSQL database shared by all companies (tenants), isolated by a company id on every tenant-owned row.

- **Admin Panel (React):** used by the Super Admin, Company Admins and Company Staff.
- **Storefront (React):** one customer store per company, company-scoped storefront APIs, on the company's own domain.
- **ERP Mobile App (Flutter, PH-6):** staff and owner app using the same APIs, permissions and module structure as the Admin Panel; offline only for billing and stock scans.
- **API (.NET):** clean layers (Api, Application, Domain, Infrastructure). OpenAPI document is the contract; clients are generated from it (TypeScript for the React apps, Dart for Flutter).
- **Tenancy:** a global query filter on the company id plus a cross-tenant guard in the data layer; the tenant is resolved from the signed-in user (or the store's domain for the storefront). A cross-tenant test runs in every integration batch.

```mermaid
flowchart LR
  SA[Super Admin / Company Admin / Staff] --> ADM[Admin Panel - React]
  CU[Customer] --> STO[Storefront - React, per company]
  ST[Staff / Owner] --> MOB[ERP Mobile App - Flutter]
  ADM --> API[.NET API: Api / Application / Domain / Infrastructure]
  STO --> API
  MOB --> API
  API --> DB[(PostgreSQL, company id on every tenant row)]
  API --> RZP[Razorpay]
  API --> MSG[Email / SMS / WhatsApp providers]
  API --> FCM[Firebase Cloud Messaging]
```

## 2. Technology decisions
| ID | Layer | Technology | Why chosen | Alternatives rejected | Status |
|----|-------|------------|-----------|----------------------|--------|
| SD-001 | Backend | .NET (ASP.NET Core Web API), .NET 10 LTS (SDK 10.0.404 installed), EF Core with Npgsql | Fixed by decision #40 of the listing; strong typing, mature tooling | none recorded | NEW 2026-11-14 10:30 |
| SD-002 | Admin Panel | React (Vite, TypeScript strict) | Decision #40; large ecosystem for data-heavy admin screens | none recorded | NEW 2026-11-14 10:30 |
| SD-003 | Storefront | React (Vite, TypeScript) as in the plan (WB-4.2.1) | Decision #40; shares the design system and API client with the Admin Panel | Next.js (better SEO and first load) is the alternative; see open question OQ-1 | NEW 2026-11-14 10:30 |
| SD-004 | Database | PostgreSQL | Decision #40; relational integrity for stock, invoices and GST; `numeric` for money, `timestamptz` for time | MySQL, SQL Server (not chosen) | NEW 2026-11-14 10:30 |
| SD-005 | Mobile | Flutter (Android first, then iOS) on the Clean Pattern Boilerplate | Decisions #41, #42, #46; the developer's own boilerplate with auth shell, flavours, CI | React Native (not chosen) | NEW 2026-11-14 10:30 |
| SD-006 | Auth | JWT access token with refresh-token rotation per device, own `users`/`user_sessions` tables | WB-1.1.2; needed for device sessions and push tokens on mobile | Entra ID or Auth0 (not chosen; extra cost and dependency) | NEW 2026-11-14 10:30 |
| SD-007 | CI | GitHub Actions: build, test, secret scan, no deploy | Repository is on GitHub; WB-1.1.1 | Azure Pipelines (the boilerplate ships an Azure pipeline, which stays for the mobile app only if chosen later) | NEW 2026-11-14 10:30 |
| SD-008 | Payments | Razorpay (platform subscriptions and storefront; COD for the storefront) | Listing §3.2, §5.4 | none recorded | NEW 2026-11-14 10:30 |
| SD-009 | Push | Firebase Cloud Messaging (and APNs for iOS) | Boilerplate already includes Firebase Messaging; WB-5.2.4 | none recorded | NEW 2026-11-14 10:30 |
| SD-010 | Hosting | Not decided. Needed before MS-5.3 (gate G3: the developer applies the infrastructure) | Listing and plan | Azure, AWS, GCP, self-hosted | NEW 2026-11-14 10:30 |
| SD-011 | iOS builds | Requires an Apple developer account and a Mac; Android is delivered first | PH-6 risk | Android only | NEW 2026-11-14 10:30 |

### 2a. Architecture decisions
Source: `developer` = stated by the developer (never overridden); `suggested` = recommended and awaiting approval at G2. Precedence: developer, then suggested, then the stack profile default.
| ID | Area | Decision | Source | Why | Enforced by | Status |
|----|------|----------|--------|-----|-------------|--------|
| SD-100 | Backend architecture style | Clean layers: Api, Application, Domain, Infrastructure; dependencies point inward | developer | Chosen at init (option "Clean layers + services"); matches WB-1.1.1 | project layout, analyzers, review checklist | NEW 2026-11-14 10:30 |
| SD-101 | Patterns | Application services per use case; FluentValidation; no CQRS, no mediator | developer | Simplest for about 10 tenants; CQRS can be added later as a CHANGED decision | code review (BE-REV) | NEW 2026-11-14 10:30 |
| SD-102 | Principles | OOP, SOLID, DRY, KISS | suggested | Standard practice | `coding-discipline` skill, code review | NEW 2026-11-14 10:30 |
| SD-103 | Data access | EF Core (Npgsql), `AsNoTracking` for reads, no raw SQL without parameters; money as `numeric` | plan (WB-1.1.1) | Plan states EF Core migrations | review, integration tests | NEW 2026-11-14 10:30 |
| SD-104 | Migrations and indexing | EF Core migrations project, every query in the tech spec names its index; `snake_case` names, `created_at/updated_at`, `company_id` first in tenant indexes | suggested | Stock and reports queries must stay fast as data grows | tech-spec "Indexes" table, review | NEW 2026-11-14 10:30 |
| SD-105 | Multi-tenancy | Shared database, `company_id` on every tenant table, EF global query filter, cross-tenant guard in the data layer, tenant from the signed-in user or the store domain | plan (WB-1.1.1) | Listing §1, §7 | cross-tenant regression suite in every integration batch | NEW 2026-11-14 10:30 |
| SD-106 | Stock engine | Lots and batches with FEFO, no negative stock, movement ledger; concurrency-safe (row locking or optimistic concurrency, decided in the tech spec) | plan (WB-1.4.2) | Core of the product | concurrency tests | NEW 2026-11-14 10:30 |
| SD-107 | API style | REST, versioned (`/v1`), OpenAPI as contract, RFC 7807 problem details, bounded paged lists, idempotency keys on creates | plan (WB-1.1.1) and listing §14.4 | Same APIs for web and mobile | contract tests | NEW 2026-11-14 10:30 |
| SD-108 | UI kit and styling | shadcn/ui on Tailwind with design tokens from `design-brief.md`; Hallmark lint on the shell | suggested | Source-owned components, good tables and forms, accessible primitives | design-system batch WB-1.1.1, review | NEW 2026-11-14 10:30 |
| SD-109 | Server state, forms, routing | TanStack Query, React Hook Form with Zod, React Router; TanStack Table for data grids | suggested | Matches the `stack-react` profile defaults | lint, review | NEW 2026-11-14 10:30 |
| SD-110 | Cross-cutting | Structured logging (Serilog), global exception handler, health endpoint, rate limiting on public endpoints, audit log of every change | suggested | Profile defaults and listing §7 | review, tests | NEW 2026-11-14 10:30 |
| SD-111 | Mobile architecture | The boilerplate's rules: Clean Architecture feature-first, `flutter_bloc`, `get_it`, `dio`, `dartz`; scaffold features and APIs with `jt_flutter_cli`; extend, never regenerate; mock repos for every API | developer (boilerplate `AGENTS.md`) | Developer's own template | `flutter analyze`, boilerplate review checklist | NEW 2026-11-14 10:30 |
| SD-112 | Offline (mobile) | Billing, stall billing and stock scans only; encrypted local queue; server re-checks FEFO and no-negative-stock on sync | developer (listing decision #43) | Keeps the app light | offline journey tests | NEW 2026-11-14 10:30 |
| SD-113 | Theming | Light and dark as CSS custom properties switched by a `dark` class on the root element; a small own theme store (no inline script, CSP SEC-UI-004), preference in `localStorage` only when the user picks Light or Dark; `next-themes` removed | developer (design C), mechanism suggested | Smallest change that fits the strict CSP and the existing tokens | token check, UI tests | IMPLEMENTED 2026-12-05 15:58 |

## 3. Non-functional targets
- Scale: about 10 companies at launch, 50 to 60 products per company.
- Isolation: no tenant can read or change another tenant's data (tested on every endpoint).
- Compliance: India GST (listing §4.21), DPDP consent and records (§7.1 Release 1 items); legal items (invoice layout, numbering) confirmed with the CA.
- Mobile: cold start about 3 s on a mid-range phone, first list page about 2 s (listing §14.7).
- Availability, RPO/RTO, latency targets for the API and the cost ceiling are not stated in the listing: open (OQ-2).

## 4. Environments and deployment
- Local: `start.cmd` runs PostgreSQL (Docker), the API and the web apps (WB-1.1.1).
- Environments dev, staging, prod; mobile flavours dev, staging, prod. Hosting provider not decided (SD-010).
- Branching: one `main`, work on a branch per work batch or feature, merge by pull request; the developer pushes (the toolkit never does).

## 5. Integrations and external systems
| System | Purpose | Protocol | Auth |
|--------|---------|----------|------|
| Razorpay | Platform subscription payments, storefront payments, webhooks | REST + webhooks | API key (test keys in dev), webhook signature |
| Email, SMS, WhatsApp providers | Notifications and marketing (WB-1.2.3, WB-2.3.4) | provider REST APIs | provider keys in a secret store |
| Firebase Cloud Messaging / APNs | Mobile push | SDK | project credentials per environment |
| Courier | Manual courier and tracking entry now; automation is Release 2 | none | none |
| GST portal / e-invoice | Not in Release 1 (fields reserved) | none | none |

## 6. Cross-cutting concerns
Logging (structured, no secrets or personal data), error format (problem details), config and secrets (user-secrets locally, a secret store when deployed, env files git-ignored), multi-tenancy (SD-105), audit trail for stock, bills and price changes, role-based permissions at two levels (RBAC defined in WB-1.1.3), i18n (English first; multi-language is Release 2), accessibility (WCAG 2.2 AA default), responsive web UI.

## 7. Decision log
| Date | Decision | Reason | Supersedes |
|------|----------|--------|-----------|
| 2026-11-14 | Backend style: clean layers with application services, no CQRS | Developer's choice at init | none |
| 2026-11-14 | Kalagee is shared on the Claude account with a 50% project share | Developer's answer at init | none |
| 2026-11-14 | PH-6 ERP Mobile App added after the web phases; customer storefront app stays in Release 2 | FeatureListing v1.5 decisions 42 to 46 | none |
| 2026-11-15 | G2 approved: documents accepted as written, including the suggested decisions SD-102, SD-104, SD-108 to SD-110 (shadcn/ui with Tailwind); storefront stays a React SPA for now (OQ-1 to be revisited before WB-4.2.1); tenant isolation stays application-level, R-1 (no database row-level security) stays open and is revisited at MS-1.1 integration | Developer said "Okay done go ahead" without changing anything | none |
| 2026-11-29 | G2 approved for MS-1.2: specs accepted as written, with the suggested defaults of OQ-12 to OQ-20 (tech-spec section 5.1); PH-1 re-sized to 4 work batches per milestone from MS-1.2 | Developer's approval | none |

## 8. Open questions
| # | Question | Owner | Resolved? |
|---|----------|-------|-----------|
| OQ-1 | The storefront is a React SPA in the plan. Public store pages need good SEO and first-load speed; Next.js (profile `stack-nextjs` is installed) would give server rendering. Keep React SPA or switch the storefront to Next.js? Decide before WB-4.2.1 (UI-first storefront). | developer | no |
| OQ-2 | Availability, backup (RPO/RTO), API latency and cost targets are not stated. | developer | no |
| OQ-3 | Suggested decisions SD-102, SD-104, SD-108 to SD-110 await approval at G2. | developer | no |
