# Backend Scope of Work — ERPKalagee

> What the backend builder must deliver. Stack comes from `SystemDesign.md` header; coding
> standards come from the stack profile skill it names. Owned by the `backend-scope` skill.
> Header: `backend: dotnet`, `database: postgresql`, profiles `stack-dotnet`, `stack-postgresql`. Scope: PH-1 (delivered), PH-2 MS-2.1 Purchasing (BE-071 to BE-081, BE-T-166 to BE-T-194, BE-REV-033 to BE-REV-035; G2 approved 2026-12-13, delivered) and PH-2 MS-2.2 Sales invoicing (BE-082 to BE-094, BE-T-195 to BE-T-225, BE-REV-036 to BE-REV-038; written 2026-12-17, waiting for G2).
> MS-1.1 items are complete; MS-1.2 items are complete (G2 approved 2026-11-29); MS-1.3 items are complete (G2 approved 2026-12-05); MS-1.4 items are one line each (`@WB-` tag) and are detailed at that milestone's G2.
> Cloud is not decided (SD-010), so local-development infrastructure (docker-compose dev database, mail catcher, CI) is part of this scope (BE-006).

## 1. Scope items

### MS-1.1 Foundation and access (full detail)

- BE-001 [IMPLEMENTED 2026-11-15 12:30] @PH-1 @WB-1.1.1 Solution skeleton with clean layers and architecture tests
  - Implements: REQ-NFR-011, TS-001, SD-100, SD-101
  - Files/modules expected: `Kalgee.sln`; `src/Kalgee.Api`, `src/Kalgee.Application`, `src/Kalgee.Domain`, `src/Kalgee.Infrastructure`, `src/Kalgee.Migrations`; `tests/Kalgee.UnitTests`, `tests/Kalgee.IntegrationTests`, `tests/Kalgee.ArchitectureTests`; `Directory.Build.props` (nullable, `TreatWarningsAsErrors`, analyzers), `Directory.Packages.props` (central package versions), `.editorconfig`, `dotnet-tools.json` (dotnet-ef).
  - Done when: `dotnet build -warnaserror` and `dotnet format --verify-no-changes` pass; architecture tests prove Domain references no framework, Application does not reference Infrastructure or Api, no MediatR/CQRS handler types exist (BE-T-001).
- BE-002 [IMPLEMENTED 2026-11-15 12:30] @PH-1 @WB-1.1.1 Persistence base: `AppDbContext`, base entity, audit columns, concurrency token, migrations assembly, `companies` stub
  - Implements: REQ-NFR-001, REQ-NFR-005, TS-001, SD-103, SD-104
  - Files/modules expected: `Infrastructure/Persistence/AppDbContext.cs`, `Persistence/Configurations/*`, `Persistence/Interceptors/AuditColumnsInterceptor.cs`, `Domain/Common/Entity.cs`, `ITenantOwned`, `IAudited`; `Application/Common/IClock.cs`; snake_case naming convention; UUID v7 ids; `xmin` concurrency token; first migration with `companies` (id, name, status, audit columns).
  - Done when: migrations apply to an empty PostgreSQL container; server stamps `created_*`/`updated_*`; a stale `version` update returns 409 (BE-T-002 to BE-T-004).
- BE-003 [IMPLEMENTED 2026-11-15 12:30] @PH-1 @WB-1.1.1 Tenancy base: tenant context, convention-based global filter, cross-tenant write guard, filter-bypass allow-list
  - Implements: REQ-NFR-001, TS-001, SD-105
  - Files/modules expected: `Application/Common/ITenantContext.cs`, `Api/Middleware/TenantResolutionMiddleware.cs`, `Infrastructure/Persistence/TenantQueryFilterConvention.cs`, `Persistence/Interceptors/TenantGuardInterceptor.cs`, `[AllowCrossTenantQuery]` marker + architecture test.
  - Done when: AC WB-1.1.1 "two companies' rows, query for A returns no B row" passes; writes of another company's row throw; missing tenant fails closed (BE-T-005 to BE-T-008).
- BE-004 [IMPLEMENTED 2026-11-15 12:30] @PH-1 @WB-1.1.1 Platform plumbing: Serilog, global problem-details handler, `/health`, OpenAPI contract test
  - Implements: REQ-NFR-011, REQ-NFR-009, TS-001, SD-107, SD-110
  - Files/modules expected: `Api/Program.cs` pipeline (order as TS-001 step 2), `Api/Errors/ProblemDetailsExceptionHandler.cs` + `ProblemCodes.cs`, `Application/Common/Errors/*` (typed exceptions: `NotFound`, `Conflict`, `BusinessRule`, `Forbidden`), `Infrastructure/Logging/RedactionPolicy.cs`, `Api/Health/*`, `tests/Kalgee.IntegrationTests/Contract/OpenApiContractTests.cs`.
  - Done when: `/health` 200/503; every error is problem+json with `code` and `traceId`; the generated OpenAPI matches `docs/api-contract.yaml` for implemented operations (BE-T-009 to BE-T-012).
- BE-005 [IMPLEMENTED 2026-11-15 12:30] @PH-1 @WB-1.1.1 API conventions: `/v1` route groups, paging standard, sort whitelist, idempotency filter and `idempotency_keys`
  - Implements: REQ-NFR-009, TS-001, SD-107
  - Files/modules expected: `Api/Endpoints/V1RouteGroup.cs`, `Application/Common/Paging/PageRequest.cs`, `PageResult<T>`, `SortSpec` (whitelist per query), `Api/Filters/IdempotencyFilter.cs`, `Infrastructure/Idempotency/*`, migration for `idempotency_keys`, daily cleanup in a hosted service; shared test helper `IdempotencyAssertions` (AC WB-1.1.1: applied to real create endpoints).
  - Done when: list without paging params returns a bounded first page with paging fields; same key twice → one record, second call returns the first result; different body → 422; concurrent same key → one 201 and a replay or 409 (BE-T-013 to BE-T-019).
- BE-006 [IMPLEMENTED 2026-11-15 12:40] @PH-1 @WB-1.1.1 Local run kit and CI (local-dev infrastructure, no cloud)
  - Implements: REQ-NFR-011, TS-001, SD-007
  - Files/modules expected: `docker-compose.dev.yml` (PostgreSQL 17 with a named volume, Mailpit SMTP 1025 / UI 8025), `.env.example` (dev-only values, no real secrets), `.gitignore` entries for `.env`, run-kit entries in `run/run.json` for `start.cmd` (db → migrations → API on 5000 → admin on 5173), `.github/workflows/ci.yml` (restore, build `-warnaserror`, format, test with Docker, `dotnet list package --vulnerable --include-transitive`, admin `npm ci`/lint/tsc/test/build/Playwright smoke, `npm audit --audit-level=high`, gitleaks), `run/secret-scan.ps1`.
  - Done when: AC WB-1.1.1 "fresh clone, `start.cmd`, health and admin shell answer within 2 minutes" (smoke, BE-T-020); CI green on a pull request.
- BE-007 [IMPLEMENTED 2026-11-28 19:49] @PH-1 @WB-1.1.2 Users, identifier normalisation, Argon2id hashing, Super Admin seeder
  - Implements: REQ-002, REQ-NFR-002, TS-002
  - Files/modules expected: `Domain/Users/User.cs` (status, role kind, lockout behaviour), `Domain/Users/EmailAddress.cs`, `MobileNumber.cs` (E.164 +91), `Application/Auth/IPasswordHasher.cs`, `Infrastructure/Security/Argon2idPasswordHasher.cs` (library choice reported by the builder, e.g. Konscious.Security.Cryptography), `Infrastructure/Seed/SuperAdminSeeder.cs` (config + user-secrets), migration for `users`.
  - Done when: no readable password in the table (AC REQ-NFR-002 #2); identifiers normalise; duplicates refused (BE-T-021 to BE-T-023).
- BE-008 [IMPLEMENTED 2026-11-28 19:49] @PH-1 @WB-1.1.2 Login, JWT issuance, refresh rotation with reuse detection, web cookie vs mobile body, lockout, security events
  - Implements: REQ-002, REQ-003, REQ-NFR-002, REQ-NFR-009, TS-002
  - Files/modules expected: `Application/Auth/AuthService.cs` (`LoginAsync`, `RefreshAsync`), `Application/Auth/Dtos/*`, validators, `Infrastructure/Security/JwtTokenService.cs`, `RefreshTokenService.cs`, `Api/Endpoints/AuthEndpoints.cs` (cookie handling, `X-Requested-With` check), migration for `user_sessions`; rate-limit policy `login` (10/min/IP).
  - Done when: AC WB-1.1.2 #1 (sign in with mobile reaches dashboard: 200 with tokens) and #2 (6th attempt after 5 failures refused with a clear message) pass; rotation and reuse detection proven (BE-T-024 to BE-T-030).
- BE-009 [IMPLEMENTED 2026-11-28 19:49] @PH-1 @WB-1.1.2 Session management: per-request session check with idle timeout, list/revoke/logout/logout-all, push token per device
  - Implements: REQ-003, REQ-NFR-009, TS-002
  - Files/modules expected: `Api/Middleware/SessionValidationMiddleware.cs` (15 s cache, eviction on revoke), `Application/Auth/SessionService.cs`, `Application/Devices/DeviceService.cs`, `Api/Endpoints/SessionEndpoints.cs`, `DeviceEndpoints.cs`.
  - Done when: AC WB-1.1.2 #3 (logout-all stops both refresh tokens), #4 (30 min idle → signed out, server side), #5 (device name listed, push token removed on logout) pass (BE-T-031 to BE-T-036).
- BE-010 [IMPLEMENTED 2026-11-28 19:49] @PH-1 @WB-1.1.2 Password recovery, invite links and change password; email sender
  - Implements: REQ-002, TS-002
  - Files/modules expected: `Application/Auth/PasswordService.cs`, `Application/Common/IEmailSender.cs`, `Infrastructure/Email/SmtpEmailSender.cs` (Mailpit in dev), `Infrastructure/Email/Templates/*` (reset, invite), migration for `password_reset_tokens`; rate-limit policies `forgot`, `reset`.
  - Done when: AC REQ-002 #2 (reset link → new password works, old refused) passes; no enumeration (BE-T-037 to BE-T-040).
- BE-011 [IMPLEMENTED 2026-11-29 01:50] @PH-1 @WB-1.1.3 Module catalogue, staff roles, effective permissions with grant ceiling, authorisation policies, `/me/permissions`
  - Implements: REQ-001, TS-003
  - Files/modules expected: migrations for `modules` (seed), `roles`, `role_permissions`, `user_roles`; `Domain/Access/PermissionSet.cs` (union, intersection, `IsSubsetOf`), `Application/Access/PermissionService.cs` (cache keyed by `permissions_version`), `Application/Access/RoleService.cs`, `Api/Authorization/PermissionPolicyProvider.cs`, `PermissionRequirementHandler.cs`, endpoint extensions `RequirePermission`, `RequireCompanyAdmin`, `RequireSuperAdmin`; fallback policy = authenticated; `Api/Endpoints/RoleEndpoints.cs`, `MeEndpoints.cs` (permissions).
  - Done when: AC WB-1.1.3 #1 (view-only role: API 403 on create/edit/delete, proven on the `staff` module in MS-1.1 and on Products in WB-1.4.4) and #2 (admin without export cannot grant export) pass; one generated 403 test per endpoint × missing action (BE-T-041 to BE-T-046).
- BE-012 [IMPLEMENTED 2026-11-29 01:50] @PH-1 @WB-1.1.3 Platform-level Company Admin roles (Super Admin defines module access for Company Admins)
  - Implements: REQ-001, TS-003
  - Files/modules expected: migrations for `admin_roles`, `admin_role_permissions` (seed "Company Admin – full"), `Application/Access/AdminRoleService.cs`, `Api/Endpoints/Platform/AdminRoleEndpoints.cs`; bump `companies.permissions_version` of affected companies on change.
  - Done when: Super Admin CRUD works, Company Admin effective permissions follow the assigned admin role, non-Super-Admin calls get 403 (BE-T-047).
- BE-013 [IMPLEMENTED 2026-11-29 01:50] @PH-1 @WB-1.1.3 Staff users: create with invite, edit, deactivate/activate, role assignment
  - Implements: REQ-001, TS-003
  - Files/modules expected: `Application/Staff/StaffService.cs`, DTOs and validators, `Api/Endpoints/StaffEndpoints.cs`; deactivate revokes sessions through `SessionService`; hook point `ILimitService` (no-op until BE-024).
  - Done when: AC REQ-001 #3 (deactivated user cannot sign in) passes; a Company Admin cannot manage themselves or another company's roles (BE-T-048 to BE-T-050).
- BE-014 [IMPLEMENTED 2026-11-29 01:50] @PH-1 @WB-1.1.3 Audit trail: interceptor, masking, append-only trigger, query endpoint
  - Implements: REQ-004, REQ-NFR-005, TS-004
  - Files/modules expected: migration for `audit_log` + trigger `trg_audit_log_append_only`, `Infrastructure/Persistence/Interceptors/AuditInterceptor.cs`, attributes `[AuditMasked]`, `[NotAudited]`, `Application/Audit/IAuditWriter.cs` (domain and security events), `Application/Audit/AuditQueryService.cs`, `Api/Endpoints/AuditEndpoints.cs`.
  - Done when: AC WB-1.1.3 #3 (any create or edit → who, when, old and new values) passes; entries cannot be changed (BE-T-051 to BE-T-054).
- BE-015 [IMPLEMENTED 2026-11-29 01:50] @PH-1 @WB-1.1.3 Profile (`/me`) and file upload/download foundation
  - Implements: REQ-001, REQ-126, TS-003
  - Files/modules expected: `Application/Profile/ProfileService.cs`, `Application/Files/FileService.cs` (magic-byte sniffing, size limits per purpose), `Application/Common/IFileStorage.cs`, `Infrastructure/Files/LocalDiskFileStorage.cs` (root outside the web root from configuration), migration for `files`, `Api/Endpoints/MeEndpoints.cs`, `FileEndpoints.cs`; Kestrel/form limits set per endpoint.
  - Done when: avatar upload/view works; too large → 413 with the limit; wrong type → 415; another company's file → 404 (BE-T-055 to BE-T-057).
- BE-016 [IMPLEMENTED 2026-11-29 03:12] @PH-1 @WB-1.1.4 Companies: CRUD, GSTIN/PAN validation and uniqueness, state code, status actions with history, soft delete
  - Implements: REQ-005, REQ-006, REQ-085, REQ-009, TS-005
  - Files/modules expected: `Domain/Companies/Company.cs` (status transitions), `Domain/Tax/Gstin.cs` (format, state code, mod-36 checksum), `Domain/Tax/Pan.cs`, `Application/Companies/CompanyService.cs`, `CompanyStatusService.cs`, validators, `Api/Endpoints/Platform/CompanyEndpoints.cs`, migration completing `companies` + `company_status_history`; login refusal for suspended/deleted companies wired into `AuthService`.
  - Done when: AC WB-1.1.4 #1 (duplicate GSTIN refused) and #2 (invalid GSTIN → field error, nothing saved), AC REQ-005 #2 (suspend → Suspended + history), AC REQ-006 #1, #2, #3 pass (BE-T-058 to BE-T-065).
- BE-017 [IMPLEMENTED 2026-11-29 03:12] @PH-1 @WB-1.1.4 Company Admin: create (exactly one), edit, reset credentials
  - Implements: REQ-005, REQ-001, TS-005
  - Files/modules expected: `Application/Companies/CompanyAdminService.cs`, partial unique index `ux_users_company_admin`, endpoints under `/v1/platform/companies/{companyId}/admin`.
  - Done when: AC WB-1.1.4 #3 (second Admin refused) and AC REQ-005 #3 (old password refused after reset) pass (BE-T-066, BE-T-067).
- BE-018 [IMPLEMENTED 2026-11-29 03:12] @PH-1 @WB-1.1.4 'Login as' (impersonation) with audit attribution; company usage overview
  - Implements: REQ-007, TS-006
  - Files/modules expected: `Application/Companies/ImpersonationService.cs`, JWT `act` claim support in `JwtTokenService`, `RequireSuperAdmin` refusing `act` tokens, `Application/Companies/UsageService.cs`, endpoints `startImpersonation`, `endImpersonation`, `getCompanyUsage`.
  - Done when: AC WB-1.1.4 #4 (change while impersonating → audit names the Super Admin and the company) passes; usage shows the user count (BE-T-068 to BE-T-071).
- BE-019 [IMPLEMENTED 2026-11-29 03:12] @PH-1 @WB-1.1.4 GST state reference data
  - Implements: REQ-085, TS-005
  - Files/modules expected: migration seed `gst_states`, `Api/Endpoints/ReferenceEndpoints.cs`.
  - Done when: list returns codes and names, used by the GSTIN validator (BE-T-072).
- BE-020 [IMPLEMENTED 2026-11-29 08:50] @PH-1 @WB-1.1.5 Milestone integration: cross-tenant regression suite, mobile-readiness and backward-compatibility checks, demo seed
  - Implements: REQ-NFR-001, REQ-NFR-009, TS-007
  - Files/modules expected: `tests/Kalgee.IntegrationTests/CrossTenant/CrossTenantSuite.cs` (endpoint enumeration via `EndpointDataSource`; exclusions only with `[CrossTenantExempt("reason")]`), `tests/Kalgee.IntegrationTests/Contract/MobileReadinessTests.cs`, oasdiff step in CI against the contract approved at the last gate (`docs/api-contract.approved.yaml` is produced by the orchestrator at G2, not by the builder), `tools/DevSeed` (dev-only demo data, refuses to run outside Development).
  - Done when: AC WB-1.1.5 #2 (company-A token, company-B id → 404/403 on every endpoint) and #3 (mobile-readiness check passes for every endpoint built so far) pass (BE-T-073 to BE-T-075).

### MS-1.2 Subscriptions and platform administration (full detail, G2 approved 2026-11-29)
Test classes carry the trait `Batch=WB-1.2.x` next to `Scenario=BE-T-...`; each batch's "Done when" runs that filter.

- BE-064 [IMPLEMENTED 2026-11-29 17:52] @PH-1 @WB-1.2.1 Database least privilege: owner, application and purge roles, grants, startup guard (built first; own change set and security review)
  - Implements: SEC-BE-009, REQ-NFR-005, TS-021
  - Files/modules expected: `ops/db/roles.sql`, `docker-compose.dev.yml` (one-shot role service), `run/run.json`, `.env.example`, CI workflow, migration for grants, `DesignTimeDbContextFactory`, `Api/Startup/DatabaseRoleGuard.cs`, test fixtures running the API as the application role.
  - Done when: BE-T-123 and BE-T-124 pass; the whole existing suite passes as the application role; `start.cmd` dry check and `run/smoke.ps1` pass on an existing volume.
- BE-021 [IMPLEMENTED 2026-11-29 17:52] @PH-1 @WB-1.2.1 Plans and plan cycles
  - Implements: REQ-008, TS-008
  - Files/modules expected: `Domain/Subscriptions/Plan.cs`, `Application/Subscriptions/PlanService.cs`, validators, `Api/Endpoints/Platform/PlanEndpoints.cs`, migration (`plans`, `plan_cycles`).
  - Done when: BE-T-076 passes; the five plan operations match the contract.
- BE-022 [IMPLEMENTED 2026-11-29 21:43] @PH-1 @WB-1.2.1 Subscription state machine, actions, snapshot and history
  - Implements: REQ-009, TS-008
  - Files/modules expected: `Domain/Subscriptions/Subscription.cs`, `BillingPeriod.cs`, `Application/Subscriptions/SubscriptionService.cs`, `Api/Endpoints/Platform/SubscriptionEndpoints.cs`, migration (`subscriptions`, `subscription_events`, `company_status_history.source`).
  - Done when: AC WB-1.2.1 #2 (BE-T-077) and BE-T-125 pass.
- BE-023 [IMPLEMENTED 2026-11-29 17:52] @PH-1 @WB-1.2.1 Job runner and daily expiry, grace and suspension job
  - Implements: REQ-009, TS-008
  - Files/modules expected: `Infrastructure/Jobs/JobRunner.cs`, `Application/Subscriptions/SubscriptionExpiryJob.cs`, migration (`job_runs`).
  - Done when: AC WB-1.2.1 #1 (BE-T-078, fake clock) and BE-T-126 pass.
- BE-024 [IMPLEMENTED 2026-11-29 21:43] @PH-1 @WB-1.2.2 Plan limit service and module gating
  - Implements: REQ-010, REQ-008, TS-009
  - Files/modules expected: `Application/Limits/PlanLimitService.cs` (replaces `NoPlanLimits`, removes shortcut(BE-013)), `StaffService` create and activate, `PermissionService` module intersection, contract additions (activate 422, usage maximums).
  - Done when: AC WB-1.2.2 #1 (BE-T-079) and BE-T-127 pass.
- BE-025 [IMPLEMENTED 2026-11-29 21:43] @PH-1 @WB-1.2.2 Fair-use rate limit per company and request metering
  - Implements: REQ-010, TS-009
  - Files/modules expected: `Api/RateLimiting/CompanyRateLimit.cs`, usage meter and flush service, migration (`usage_counters`).
  - Done when: AC WB-1.2.2 #2 (BE-T-080) and BE-T-128 pass.
- BE-026 [IMPLEMENTED 2026-11-29 21:43] @PH-1 @WB-1.2.2 Notification service, preferences and reminder job
  - Implements: REQ-123, REQ-009, TS-009
  - Files/modules expected: `Application/Notifications/*`, new email templates, `Api/Endpoints/NotificationEndpoints.cs`, `SubscriptionReminderJob`, migration (`notifications`, `notification_preferences`).
  - Done when: AC WB-1.2.2 #3 (BE-T-081, BE-T-128) passes.
- BE-027 [IMPLEMENTED 2026-11-29 21:43] @PH-1 @WB-1.2.2 Billing settings, subscription GST invoices, numbering, PDF and renewal invoice job
  - Implements: REQ-011, TS-010
  - Includes: `listMySubscriptionInvoices` and `downloadMySubscriptionInvoicePdf` (the company's own invoices, REQ-011).
  - Files/modules expected: `Domain/Billing/*`, `Application/Billing/InvoiceService.cs`, `RenewalInvoiceJob`, `Infrastructure/Pdf/*`, platform settings (billing section), migration (`platform_settings`, `document_sequences`, `subscription_invoices`).
  - Note: builds `getPlatformSettings` and `updatePlatformSettings` with the full contract shapes; only `billing` is stored until BE-032, and secrets answer 422 `secret-store-not-configured`.
  - Done when: BE-T-082 and BE-T-129 pass.
- BE-028 [IMPLEMENTED 2026-11-29 21:43] @PH-1 @WB-1.2.2 Manual payments, payment history and renewal on payment
  - Implements: REQ-011, TS-010
  - Includes: `listMySubscriptionInvoices` and `downloadMySubscriptionInvoicePdf`, where the company sees the paid state of its invoices (REQ-011; built under BE-027).
  - Files/modules expected: `Application/Billing/PaymentService.cs` (one "invoice paid" transaction, reused by BE-065), endpoints, migration (`subscription_payments`).
  - Done when: AC WB-1.2.2 #4 (BE-T-130) passes.
- BE-065 [IMPLEMENTED 2026-11-30 07:46] @PH-1 @WB-1.2.3 Razorpay order and signed webhook
  - Implements: REQ-011, TS-022
  - Files/modules expected: `Application/Billing/RazorpayWebhookService.cs`, `IPaymentGateway`, `Infrastructure/Razorpay/*` (named `HttpClient`), endpoints, migration (`webhook_events`, Razorpay columns).
  - Done when: AC WB-1.2.3 #1 and #2 (BE-T-083), BE-T-131 and BE-T-132 pass. BE-M-001 stays a manual check.
- BE-032 [IMPLEMENTED 2026-11-30 07:46] @PH-1 @WB-1.2.3 Secret store and platform settings (built before BE-065)
  - Implements: REQ-016, REQ-NFR-008, TS-011
  - Files/modules expected: `Application/Secrets/SecretStore.cs`, `PlatformSettingsService.cs`, email and storage settings wiring, endpoints, migration (`secret_values`).
  - Done when: BE-T-087 passes.
- BE-029 [IMPLEMENTED 2026-11-30 07:46] @PH-1 @WB-1.2.3 Platform dashboard and reports
  - Implements: REQ-013, TS-011
  - Files/modules expected: `Application/Platform/DashboardService.cs`, `ReportService.cs`, endpoints.
  - Done when: BE-T-084 passes.
- BE-030 [IMPLEMENTED 2026-11-30 07:46] @PH-1 @WB-1.2.3 Announcements and maintenance notices with per-user dismissal
  - Implements: REQ-014, TS-011
  - Files/modules expected: `Application/Platform/AnnouncementService.cs`, endpoints, migration.
  - Done when: AC WB-1.2.3 #3 (BE-T-085) passes.
- BE-031 [IMPLEMENTED 2026-11-30 07:46] @PH-1 @WB-1.2.3 Compliance profiles and global category master
  - Implements: REQ-015, REQ-083, TS-011
  - Files/modules expected: seed of `compliance_profiles`, `GlobalCategoryService.cs`, endpoints, migration.
  - Done when: BE-T-086 passes.
- BE-033 [IMPLEMENTED 2026-11-30 07:46] @PH-1 @WB-1.2.3 Super Admin activity log query
  - Implements: REQ-004, REQ-007, TS-011
  - Files/modules expected: `AuditQueryService` platform query, endpoint, index migration.
  - Done when: BE-T-088 passes.
- BE-034 [IMPLEMENTED 2026-11-30 07:46] @PH-1 @WB-1.2.3 Company offboarding: export job, cancel and retention deletion job
  - Implements: REQ-017, SEC-BE-015, TS-011
  - Files/modules expected: `Application/Platform/Offboarding/*` (export, purge through `ConnectionStrings:Purge`), migration (`offboarding_requests`, `companies.purged_at`, partial unique indexes, audit trigger allowing the purge role).
  - Done when: AC WB-1.2.3 #4 (BE-T-089) and BE-T-133 pass.
- BE-035 [IMPLEMENTED 2026-11-30 09:39] @PH-1 @WB-1.2.4 Milestone integration: subscription journey with a fake clock, limits, payment renewal, MS-1.1 regression, cross-tenant and mobile-readiness re-run
  - Implements: REQ-008 to REQ-011, REQ-NFR-001, TS-020
  - Files/modules expected: integration journey, `docs/demo/MS-1.2.md`.
  - Done when: BE-T-090 and the full suite pass.
- BE-067 [IMPLEMENTED 2026-11-30 09:39] @PH-1 @WB-1.2.4 Names for referenced ids in audit entries (rest of BUG-004)
  - Implements: REQ-004, REQ-NFR-005, TS-023
  - Files/modules expected: `AuditQueryService` label resolution, contract addition `AuditEntry.labels`.
  - Done when: BE-T-134 passes.

### MS-1.3 Company setup and master data (full detail, G2 approved 2026-12-05)
Test classes carry the trait `Batch=WB-1.3.x` next to `Scenario=BE-T-...`; each batch's "Done when" runs that filter. Every item: routes under `/v1`, DTOs only, validators per request, problem codes added to `ProblemCodes`, new tenant tables in the offboarding export allow-list, purge list and purge grants (BE-REV-026), queries as named in tech spec 3.6. Security: see `security.md` (SEC-BE-012, SEC-BE-014, SEC-BE-017, SEC-BE-018).

- BE-036 [IMPLEMENTED 2026-12-05 20:31] @PH-1 @WB-1.3.1 Company profile and settings for the Company Admin (`company_settings`; GSTIN/PAN read-only; stock rules read-only; idle-timeout override; bank account number encrypted; company logo upload)
  - Implements: REQ-059, REQ-006, REQ-003, REQ-NFR-008, TS-012 (steps 1 to 5, 11)
  - Operations: getCompanyProfile, updateCompanyProfile, getCompanySettings, updateCompanySettings; delta to uploadFile and getFile (company logo, TS-012 step 2).
  - Files/modules expected: `Domain/CompanySetup/CompanySettings.cs`, `StockRules.cs`; `Application/CompanySetup/CompanyProfileService.cs`, `CompanySettingsService.cs`, DTOs and validators, `IIdleTimeoutResolver` (+ cached implementation); `Application/Secrets/SecretScopes.cs`; `Application/Files/FileService.cs` (company-logo for `company_admin`, Super Admin reads company logos); `AuthService` and `SessionService` use the resolver; `Api/Endpoints/CompanySetupEndpoints.cs` (`RequireCompanySetup`: Company Admin or 'login as', TS-012 step 9; staff refused); EF configuration; migration `Ms13CompanySetup` (part); `CompanyExportReader` and `CompanyPurger` lists.
  - Done when: BE-T-091, BE-T-135, BE-T-136 and BE-T-148 (company tables of this batch) pass.
- BE-037 [IMPLEMENTED 2026-12-05 20:31] @PH-1 @WB-1.3.1 Master Configuration with toggles, key fields, key format validators (no outbound calls), active rule, masked reads and key access events (`master_configuration`)
  - Implements: REQ-060, REQ-NFR-008, TS-012 (steps 6 to 9, 11)
  - Operations: getMasterConfiguration, updateMasterConfigurationFeature.
  - Files/modules expected: `Domain/CompanySetup/FeatureCatalogue.cs`, `FeatureState.cs` (pure evaluation), `MasterConfigurationEntry.cs`; `Application/CompanySetup/MasterConfigurationService.cs`, `IFeatureGate` (+ implementation for later phases), `IFeatureKeyValidator` per feature (format checks only); security events `secret-saved` and `secret-used` through `IAuditWriter`; endpoints; migration `Ms13CompanySetup` (part, with `grant select, delete on secret_values to kalgee_purge`); purge of company-scope secrets in `CompanyPurger`.
  - Done when: BE-T-092, BE-T-137, BE-T-138 and BE-T-148 (company-scope secrets purged) pass.
- BE-038 [IMPLEMENTED 2026-12-05 20:31] @PH-1 @WB-1.3.1 Company subscription view (plan, usage vs limits, renewal date); invoices stay on the existing `listMySubscriptionInvoices`
  - Implements: REQ-059, REQ-010, TS-012 (step 10)
  - Operations: getMySubscription.
  - Files/modules expected: `Application/CompanySetup/MySubscriptionService.cs` (reuses the latest-subscription query and the staff count of `PlanLimitService`, extracted to one shared method rather than copied), DTO, endpoint.
  - Done when: BE-T-093 passes.
- BE-041 [IMPLEMENTED 2026-12-05 20:31] @PH-1 @WB-1.3.1 Units and conversions with the conversion service (`units`, `unit_conversions`)
  - Implements: REQ-020, TS-013 (steps 1 to 3)
  - Operations: listUnits, createUnit, updateUnit, deleteUnit, listUnitConversions, createUnitConversion, deleteUnitConversion, convertUnits.
  - Files/modules expected: `Domain/Masters/Unit.cs`, `UnitConversion.cs`, `UnitConverter.cs` (pure); `Application/Masters/UnitService.cs`, DTOs, validators; `Api/Endpoints/MasterEndpoints.cs` (units part); migration `Ms13CompanySetup` (part).
  - Done when: BE-T-096 and BE-T-139 pass.
- BE-039 [IMPLEMENTED 2026-12-06 00:03] @PH-1 @WB-1.3.2 Categories and sub-categories (own + global read-only, compliance profile) (`categories`); compliance profiles for company users; global-category delete refused while used
  - Implements: REQ-020, REQ-015, TS-013 (steps 4 to 9)
  - Operations: listCategories, createCategory, updateCategory, deleteCategory, listReferenceComplianceProfiles; delta to deleteGlobalCategory (foreign-key violation → 422 `category-in-use`).
  - Files/modules expected: `Domain/Masters/Category.cs`; `Application/Masters/CategoryService.cs` (TS-013.Q1 union query), `ReferenceDataService` (profiles), `GlobalCategoryService.DeleteAsync` (FK mapping); endpoints; migration `Ms13CatalogueAndTax` (part).
  - Done when: BE-T-094 and BE-T-140 pass.
- BE-040 [IMPLEMENTED 2026-12-06 00:03] @PH-1 @WB-1.3.2 Brands (`brands`)
  - Implements: REQ-020, TS-013 (step 10)
  - Operations: listBrands, createBrand, updateBrand, deleteBrand.
  - Files/modules expected: `Domain/Masters/Brand.cs`, `Application/Masters/BrandService.cs`, endpoints, migration (part).
  - Done when: BE-T-095 passes.
- BE-042 [IMPLEMENTED 2026-12-06 00:03] @PH-1 @WB-1.3.2 Suppliers with GSTIN validation and state code (`suppliers`)
  - Implements: REQ-020, REQ-085, TS-013 (step 11)
  - Operations: listSuppliers, createSupplier, getSupplier, updateSupplier.
  - Files/modules expected: `Domain/Masters/Supplier.cs` (uses `Gstin`), `Application/Masters/SupplierService.cs`, validators, endpoints, migration (part).
  - Done when: BE-T-097 and BE-T-141 pass.
- BE-043 [IMPLEMENTED 2026-12-06 00:03] @PH-1 @WB-1.3.2 Country-aware tax master with India GST seed (`tax_systems`, `tax_rates`, `hsn_codes`)
  - Implements: REQ-021, REQ-084 (search aid), TS-014 (steps 1, 2)
  - Operations: listTaxSystems, listTaxRates, listHsnCodes.
  - Files/modules expected: `Domain/Tax/TaxSystem.cs`, `TaxRate.cs`, `HsnCode.cs`; `Application/Tax/TaxMasterService.cs`; `Api/Endpoints/TaxEndpoints.cs`; migrations `Ms13CatalogueAndTax` (tables, read-only grants) and `Ms13TaxSeed` (IN-GST, rates of OQ-31, `Seed/hsn-in.csv` with original short descriptions).
  - Done when: BE-T-098 passes.
- BE-044 [IMPLEMENTED 2026-12-06 00:03] @PH-1 @WB-1.3.2 Company tax defaults, tax types and `TaxCalculator` (inclusive/exclusive)
  - Implements: REQ-062, TS-014 (steps 3, 4)
  - Operations: getCompanyTaxDefaults, updateCompanyTaxDefaults (without the rate change record, which BE-066 adds).
  - Files/modules expected: `Domain/Tax/TaxCalculator.cs`, `TaxType.cs`, `SupplyType.cs`, `GstSplit.cs`; `Application/Tax/CompanyTaxDefaultsService.cs`; endpoints; migration (part).
  - Done when: BE-T-099, BE-T-142 and BE-T-143 pass; `TaxCalculator` has 100% branch coverage.
- BE-066 [IMPLEMENTED 2026-12-06 03:30] @PH-1 @WB-1.3.3 Tax default change: rule for products on the default, `tax_rate_changes` record and history; apply-to-selected and the database propagation are wired with products in WB-1.4.1 (OQ-21)
  - Implements: REQ-062, TS-014 (steps 5 to 7)
  - Operations: updateCompanyTaxDefaults (adds the record and the port call), listTaxRateChanges; applyTaxDefaultToProducts stays unmapped until WB-1.4.1.
  - Files/modules expected: `Domain/Tax/TaxDefaultPolicy.cs`, `TaxRateChange.cs`; `Application/Tax/TaxRateChangeService.cs`, port `IProductTaxRates` with `NoProductTaxRates`; endpoint; migration `Ms13ImportExport` (part: `tax_rate_changes`, append-only revoke, purge grant).
  - Done when: BE-T-144 and BE-T-145 pass.
- BE-045 [IMPLEMENTED 2026-12-06 03:30] @PH-1 @WB-1.3.3 Place-of-supply service (CGST+SGST vs IGST from state codes)
  - Implements: REQ-085, REQ-062, TS-014 (step 8)
  - Operations: calculatePlaceOfSupply.
  - Files/modules expected: `Domain/Tax/PlaceOfSupply.cs`; `Application/Tax/PlaceOfSupplyService.cs` (uses `Gstin`, `gst_states`, `TaxCalculator`, company tax defaults); endpoint.
  - Done when: BE-T-100 passes.
- BE-046 [IMPLEMENTED 2026-12-06 03:30] @PH-1 @WB-1.3.3 Import framework: template, upload, background validation, preview, row fix, re-validate, idempotent confirm, audit, cleanup (`import_jobs`, `import_rows`)
  - Implements: REQ-022, TS-015 (steps 1 to 7, 9)
  - Operations: downloadImportTemplate, uploadImport, getImportJob, listImportRows, fixImportRow, revalidateImport, confirmImport.
  - Files/modules expected: `Application/Imports/ImportService.cs`, `IImportDefinition.cs`, `ImportDefinitionRegistry.cs`, `IImportQueue.cs`, `ImportCleanupJob.cs`, `ISpreadsheetReader`/`ISpreadsheetWriter`; `Infrastructure/Spreadsheets/*` (ClosedXML, CsvHelper, zip limits; packages added to `Directory.Packages.props` with the licence check of OQ-34); `Infrastructure/Imports/ImportWorker.cs` (hosted service, restart recovery, advisory lock); `Api/Endpoints/ImportExportEndpoints.cs` (5 MB request limit on upload, dynamic `<entity>:create` check); test inline queue; migration `Ms13ImportExport` (part).
  - Done when: BE-T-101, BE-T-146, BE-T-147 and BE-T-149 pass.
- BE-047 [IMPLEMENTED 2026-12-06 03:30] @PH-1 @WB-1.3.3 Export framework (xlsx/csv, formula-safe, audited)
  - Implements: REQ-022, TS-015 (step 8)
  - Operations: exportEntity.
  - Files/modules expected: `Application/Imports/ExportService.cs` (reuses `SafeCsv`, moved to `Application/Common/SafeCsv.cs` so offboarding and export share it), writer in Infrastructure, endpoint (`<entity>:export`), `data-export` security event.
  - Done when: BE-T-102 passes.
- BE-048 [IMPLEMENTED 2026-12-06 03:30] @PH-1 @WB-1.3.3 Import/export definitions for categories, brands, units and suppliers
  - Implements: REQ-022, REQ-020, REQ-085, TS-015 (step 1 table)
  - Files/modules expected: `Application/Masters/Imports/CategoryImportDefinition.cs`, `BrandImportDefinition.cs`, `UnitImportDefinition.cs` (`unknown-unit`), `SupplierImportDefinition.cs`; each calls the rules of its master service (no second copy, BE-REV-027).
  - Done when: BE-T-103 passes (and BE-T-101 for units).
- BE-049 [IMPLEMENTED 2026-12-06 09:04] @PH-1 @WB-1.3.4 Milestone integration: company setup from zero incl. imports, MS-1.1/1.2 regression, cross-tenant re-run
  - Implements: REQ-059, REQ-060, REQ-020 to REQ-022, REQ-062, REQ-085, REQ-NFR-001, REQ-NFR-009, TS-020 (WB-1.3.4 detail)
  - Files/modules expected: `tests/Kalgee.IntegrationTests/Journeys/CompanySetupJourneyTests.cs`, `docs/demo/MS-1.3.md`, `docs/demo/data/MS-1.3/*.csv` (original dummy data); fixes found by the regression.
  - Done when: BE-T-104 passes and the whole suite passes, including BE-T-073 to BE-T-075 over the new routes.

### MS-1.4 Products and the stock engine (full detail written 2026-12-06, waiting for G2)
Conventions as for MS-1.3 (trait `Batch=WB-1.4.x` next to `Scenario=BE-T-...`; routes, DTOs, validators, `ProblemCodes`, offboarding lists and purge grants per new tenant table, queries as named in tech spec 3.7). Patterns per SD-101: commands and read queries are application service methods; the stock engine is the only writer of quantities (SD-106). Security: see `security.md` (SEC-BE-019 to SEC-BE-022, SEC-BE-013, SEC-BE-014, SEC-BE-018).

- BE-050 [IMPLEMENTED 2026-12-06 21:20] @PH-1 @WB-1.4.1 Product master with prices, tax pre-fill, HSN, compliance by profile, plan limit, usage count; creates the `stock_items` row (`products`, `product_compliance`, `stock_items`)
  - Implements: REQ-023, REQ-083, REQ-084, REQ-010, REQ-007 (usage), TS-016 (steps 1 to 3, 6, 8 to 12)
  - Operations: getProductDefaults (new), listProducts, createProduct, getProduct, updateProduct, deleteProduct; deltas: deleteBrand/deleteUnit/deleteCategory refuse while products use them.
  - Files/modules expected: `Domain/Products/Product.cs`, `ProductCompliance.cs`, `ComplianceRules.cs` (pure), `Barcode.cs` (GS1 check digit), `Domain/Stock/StockItem.cs` (row and `internal` quantity setter); `Application/Products/ProductService.cs`, `ProductQueryService.cs` (TS-016.Q1, `fields` allow-list), DTOs, validators; `Application/Limits/PlanLimitService.EnsureCanCreateProductAsync` (company lock, active products); `UsageService` and `MySubscriptionService` count products (one shared query); `Api/Endpoints/ProductEndpoints.cs` (`{productId:guid}` so `/v1/products/defaults` does not clash); migrations `Ms14Products` (part) and `Ms14ComplianceSeed`; `CompanyExportReader`, `CompanyPurger`, cross-tenant seed, contract test `ImplementedOperations`.
  - Done when: BE-T-105, BE-T-150, BE-T-151, BE-T-154, BE-T-156 and BE-T-148 (product tables) pass.
- BE-069 [IMPLEMENTED 2026-12-06 21:20] @PH-1 @WB-1.4.1 Product images: `product-image` upload purpose, two renditions, image order (`product_images`, `files.has_renditions`)
  - Implements: REQ-126, REQ-023, TS-016 (step 7)
  - Operations: setProductImages; deltas: uploadFile (purposes `product-image`, and `label-design` from WB-1.4.3), getFile (`size`).
  - Files/modules expected: `Application/Files/FileService.cs` (purpose table with limits and permission per purpose instead of the two-value check), `ImageRenditionService` with port `IImageProcessor` (decode with a 24-megapixel limit, WebP 160 and 800 px); `Infrastructure/Images/SkiaImageProcessor.cs` (SkiaSharp + NativeAssets package, licence recorded, OQ-39); `Application/Products/ProductImageService.cs`; migration `Ms14Products` (part).
  - Done when: BE-T-152 passes.
- BE-068 [IMPLEMENTED 2026-12-06 21:20] @PH-1 @WB-1.4.1 Tax rates on products: default propagation on rows, apply to selected, product rate changes (closes shortcut(BE-066), OQ-21)
  - Implements: REQ-062, TS-016 (steps 3 to 5), TS-014 (steps 5, 6)
  - Operations: applyTaxDefaultToProducts (mapped now); updateCompanyTaxDefaults now returns the real `productsUpdated`.
  - Files/modules expected: `Application/Products/ProductTaxRates.cs` (`IProductTaxRates`, TS-016.Q2 set update; registration replaces `NoProductTaxRates`, which is deleted), `Application/Products/ProductTaxService.cs` (apply to selected, rate change rows); FK on `tax_rate_changes.product_id` in `Ms14Products`.
  - Done when: BE-T-144 still passes and BE-T-153 passes (MS-1.3 AC #1 on real products).
- BE-062 [IMPLEMENTED 2026-12-06 21:20] @PH-1 @WB-1.4.1 Product import/export definition with HSN, tax rate and compliance columns (reuses BE-046/BE-047)
  - Implements: REQ-084, REQ-022, REQ-062, TS-019 (step 8)
  - Operations: downloadImportTemplate, uploadImport, exportEntity and the job operations for `entity=products` (no contract change).
  - Files/modules expected: `Application/Products/Imports/ProductImportDefinition.cs` (calls `ProductService`, never writes tables, BE-REV-027), registry entry, examples of original dummy data.
  - Done when: BE-T-121 and BE-T-155 pass.
- BE-051 [IMPLEMENTED 2026-12-07 19:10] @PH-1 @WB-1.4.2 Stock schema migration: `inventory_lots`, `stock_batches`, `stock_movements` (append-only trigger and revoke), `stock_adjustments` (kind, value, pinned and new holding), `approval_requests`, CHECK constraints and the TS-017 indexes (`stock_items` exists from WB-1.4.1, C-5)
  - Implements: REQ-024, REQ-032, TS-017, tech spec 3.3 and 3.7
  - Files/modules expected: `Domain/Stock/*` entities; EF configurations; migration `Ms14StockEngine` (raw SQL only for CHECKs, partial indexes, trigger, grants); offboarding lists; architecture test that quantity setters are `internal` and called only from `StockPosting`.
  - Done when: BE-T-106 and BE-T-148 (stock tables) pass.
- BE-052 [IMPLEMENTED 2026-12-07 19:10] @PH-1 @WB-1.4.2 `StockPostingService` + `FefoAllocator`: ordered `FOR UPDATE` item locks, lock timeout, all-or-nothing postings, ledger with `balance_after`, error mapping (`insufficient-stock`, `stock-busy`), idempotency completed in the posting transaction
  - Implements: REQ-024, REQ-025, REQ-033, TS-017 (design and MS-1.4 steps 1 to 3, 8, 9)
  - Files/modules expected: `Domain/Stock/FefoAllocator.cs` (pure, 100% branch coverage), `StockPosting.cs`; `Application/Stock/StockPostingService.cs` (lock query TS-017.Q4 via `FromSql`, `SET LOCAL lock_timeout`), `HoldingNumberGenerator`; `Application/Common/Idempotency/IIdempotencyContext` with `CompleteInTransaction` and the 60 s takeover in `IdempotencyStore` (upgrade of shortcut(BE-005) for posting routes); problem codes.
  - Done when: BE-T-107 to BE-T-111, BE-T-158 and BE-T-159 pass.
- BE-053 [IMPLEMENTED 2026-12-07 19:10] @PH-1 @WB-1.4.2 Opening stock (lots and batches, Idempotency-Key required)
  - Implements: REQ-024, REQ-032, TS-017 (MS-1.4 step 4)
  - Operations: postOpeningStock.
  - Files/modules expected: `Application/Stock/OpeningStockService.cs`, DTOs, validator (unit decimals), endpoint; price history rows for lots arrive with BE-056 (the call is a port `IPriceHistoryWriter` with a no-op until WB-1.4.3).
  - Done when: BE-T-112 passes.
- BE-054 [IMPLEMENTED 2026-12-07 23:30] @PH-1 @WB-1.4.2 Adjustments with reason and approval value; approval inbox (approve runs the posting with a fresh check, reject); notifications (detail extended 2026-12-07 19:30, CHG-103)
  - Implements: REQ-026, REQ-025, TS-017 (MS-1.4 steps 5, 6, 6a), TS-009 (step 5)
  - Operations: createStockAdjustment, listStockAdjustments, listApprovals, approveRequest, rejectRequest; contract types for listNotifications, getNotificationPreferences, updateNotificationPreferences.
  - Files/modules expected: `Application/Stock/AdjustmentService.cs`, `Application/Approvals/ApprovalService.cs` (conditional status update with `version`), notification templates `approval-requested` and `approval-decided`; endpoints (`RequireCompanyAdmin` on approvals).
  - Remaining for this item (CHG-103, 2026-12-07 19:30; closes shortcut(BE-054); follow-up of WB-1.4.2, about 2 points, before WB-1.4.3): `NotificationType` += `ApprovalRequested`, `ApprovalDecided` (Domain enum with contract spellings); `NotificationTypeText.Check` and EF migration `ApprovalNotifications` (replace `ck_notifications_type`, `ck_notification_preferences_type`); `NotificationContent` gains `Link`, stored by `NotifyAsync`; per-type email default (`NotificationTypes.EmailDefault`, off only for `approval-decided`) used by `NotifyAsync` and `NotificationInboxService.GetPreferencesAsync`; `NotificationTemplates.ApprovalRequested` / `ApprovalDecided`; calls in `AdjustmentService` (202 path; the TS-018 wastage path reuses it) and `ApprovalService` (approve, reject, both failure kinds) inside the transaction, emails after the commit. Touches BE-026 code: BE-T-081 and BE-T-128 must still pass (BE-026 stays IMPLEMENTED). Regenerate `apps/admin/src/api/schema.ts` from the contract.
  - Done when: BE-T-113 and BE-T-157 (including its notification cases) pass, and BE-T-081, BE-T-128, BE-T-012 still pass.
- BE-055 [IMPLEMENTED 2026-12-07 19:10] @PH-1 @WB-1.4.2 Stock queries: on hand per item and per lot/batch, ledger, FEFO allocation preview
  - Implements: REQ-024, REQ-032, REQ-033, TS-017 (MS-1.4 step 7)
  - Operations: listStockItems, getStockItem, listStockMovements, previewStockAllocation.
  - Files/modules expected: `Application/Stock/StockQueryService.cs` (TS-017.Q1 to Q3; finished goods only until WB-1.4.3 adds the other masters to the Q2 join), DTOs, endpoints.
  - Done when: BE-T-114 passes.
- BE-056 [IMPLEMENTED 2026-12-12 09:14] @PH-1 @WB-1.4.3 Raw material master, manual stock-in lots, price history (latest, weighted average) (`raw_materials`, `price_history`)
  - Implements: REQ-031, REQ-032, TS-018 (steps 1, 4, 5)
  - Operations: listRawMaterials, createRawMaterial, updateRawMaterial, getRawMaterialPriceHistory, postStockReceipt.
  - Files/modules expected: `Domain/StockMasters/RawMaterial.cs`, `PriceSummary.cs` (pure); `Application/StockMasters/RawMaterialService.cs`, `PriceHistoryService.cs` (replaces the no-op `IPriceHistoryWriter`); `Application/Stock/StockReceiptService.cs`; endpoints; migration `Ms14StockMasters` (part, append-only revoke on `price_history`).
  - Done when: BE-T-115 and BE-T-160 (raw materials) pass.
- BE-057 [IMPLEMENTED 2026-12-12 09:14] @PH-1 @WB-1.4.3 Packing items master with stock through the engine (`packing_items`)
  - Implements: REQ-037, TS-018 (step 2)
  - Operations: listPackingItems, createPackingItem, updatePackingItem.
  - Files/modules expected: `Domain/StockMasters/PackingItem.cs`, `Application/StockMasters/PackingItemService.cs`, endpoints, migration (part).
  - Done when: BE-T-116 and BE-T-160 (packing) pass.
- BE-058 [IMPLEMENTED 2026-12-12 09:14] @PH-1 @WB-1.4.3 Label master with stock; wastage/spoilage/misprint postings and wastage list (`labels`)
  - Implements: REQ-037, REQ-031, TS-018 (steps 3, 6, 7)
  - Operations: listLabels, createLabel, updateLabel, recordWastage, listWastage.
  - Files/modules expected: `Domain/StockMasters/Label.cs`; `Application/StockMasters/LabelService.cs` (design file of purpose `label-design`, PDF by `%PDF-`, 5 MB); `Application/Stock/WastageService.cs` (adjustment of kind `wastage`, same approval path); endpoints; migration (part).
  - Done when: BE-T-117, BE-T-160 (labels) and BE-T-161 pass.
- BE-059 [IMPLEMENTED 2026-12-12 09:14] @PH-1 @WB-1.4.3 Daily alert job (low stock once per breach, expiry 30/15/7 from settings), alerts and notifications (`alerts`; no `alert_rules`, C-6)
  - Implements: REQ-027, REQ-037, TS-019 (steps 2, 3)
  - Operations: listAlerts, acknowledgeAlert.
  - Files/modules expected: `Domain/Alerts/StockAlert.cs`, `ExpiryThresholds.cs` (pure); `Application/Alerts/StockAlertJob.cs` (`IScheduledJob`, `[AllowCrossTenantQuery]` only for the company list), `AlertService.cs`; notification template `stock-alerts`; migration (part).
  - Done when: BE-T-118 and BE-T-162 pass.
- BE-060 [IMPLEMENTED 2026-12-12 09:14] @PH-1 @WB-1.4.3 Stock valuation at cost and at selling price; batch-wise expiry view; per-item thresholds
  - Implements: REQ-028, REQ-027, REQ-037, TS-019 (steps 1, 4, 5)
  - Operations: getStockValuation, listBatchExpiry, setStockThresholds.
  - Files/modules expected: `Application/Stock/ValuationService.cs` (TS-019.Q3), `ExpiryQueryService.cs` (Q5), `StockThresholdService.cs`; `StockQueryService` Q2 join extended to the three masters; endpoints.
  - Done when: BE-T-119 and BE-T-164 pass.
- BE-061 [IMPLEMENTED 2026-12-12 13:50] @PH-1 @WB-1.4.3 Barcode/QR images and label-sheet PDF (first part to move to WB-1.4.4 if the re-size is approved)
  - Implements: REQ-029, TS-019 (steps 6, 7)
  - Operations: getProductBarcode, printBarcodeLabels.
  - Files/modules expected: `Application/Barcodes/BarcodeService.cs`, `LabelSheetService.cs` (MigraDoc), port `IBarcodeRenderer`; `Infrastructure/Barcodes/ZxingBarcodeRenderer.cs` (ZXing.Net, licence recorded, OQ-43); endpoints with `Content-Disposition`.
  - Done when: BE-T-120 and BE-T-163 pass.
- BE-063 [IMPLEMENTED 2026-12-12 13:50] @PH-1 @WB-1.4.4 Phase integration: products and stock journey, full PH-1 regression, cross-tenant suite, REQ-001 AC 1 on Products, REQ-007 AC 2 with product counts, `/security-audit` scanners, demo `docs/demo/PH-1.md`
  - Implements: REQ-023 to REQ-033, REQ-037, REQ-083, REQ-084, REQ-001, REQ-007, REQ-NFR-001, REQ-NFR-009, TS-020 (WB-1.4.4 detail)
  - Files/modules expected: `tests/Kalgee.IntegrationTests/Journeys/ProductsAndStockJourneyTests.cs`, `docs/demo/PH-1.md`, `docs/demo/data/PH-1/*.csv` (original dummy data); fixes found by the regression.
  - Done when: BE-T-122 passes and the whole suite passes, including BE-T-073 to BE-T-075 over the new routes.
- BE-070 [IMPLEMENTED 2026-12-12 13:50] @PH-1 @WB-1.4.4 PH-1 gate shortcuts: per-user upload rate limit and daily clean-up of unreferenced files (closes shortcut(BE-015))
  - Implements: REQ-126, SEC-BE-013, TS-020 (WB-1.4.4 step 3)
  - Files/modules expected: rate-limit policy `uploads` (30 per minute per user, 429 with `Retry-After`) on `uploadFile`; `Application/Files/OrphanFileCleanupJob.cs` (files older than 24 hours that no user photo, company logo, product image or label refers to; storage and row removed; allow-listed cross-tenant job).
  - Done when: BE-T-165 passes.

### MS-2.1 Purchasing (PH-2, full detail written 2026-12-13, waiting for G2)
Every item follows TS-025 to TS-029 and the "Shared rules for MS-2.1" there (permissions, numbering, lock order, money and tax, idempotency, audit and offboarding); pattern: application service method per use case (command or read query, SD-101), queries and indexes of tech spec 3.8 (SD-104). Code under `Domain/Purchasing`, `Application/Purchasing`, `Api/Endpoints/Purchasing*Endpoints.cs`. Tests carry `[Trait("Scenario","BE-T-nnn")]` and `[Trait("Batch","WB-2.1.n")]`. Regenerate `apps/admin/src/api/schema.ts` from the contract in each batch.

- BE-071 [IMPLEMENTED 2026-12-13 15:11] @PH-2 @WB-2.1.1 Purchasing foundation: five modules, document numbers, PO approval value, migration `Ms21PurchaseOrders`
  - Implements: REQ-038, TS-025 (shared rules), OQ-55 to OQ-57
  - Files/modules expected: `Domain/Access/ModuleCatalogue.cs` (`purchase_orders`, `goods_receipts`, `purchase_bills`, `purchase_returns`, `supplier_payments`); `Domain/Purchasing/DocumentTotals.cs` (pure, on `TaxCalculator`); `Application/Purchasing/DocumentNumberService.cs` (`INSERT … ON CONFLICT … RETURNING` in the caller's transaction); `CompanySettings.PoApprovalValue` + DTO/validator; `ApprovalRequestType.PurchaseOrder`; migration `Ms21PurchaseOrders` (tables and indexes of 3.8 for 2.1.1, modules rows + plan enablement, approval CHECK, grants, export/purge lists).
  - Done when: BE-T-167 and BE-T-172 pass; BE-T-148 still passes with the new tables.
- BE-072 [IMPLEMENTED 2026-12-13 15:11] @PH-2 @WB-2.1.1 Purchase orders: create, edit draft, submit with approval, approve/reject, cancel, list and view
  - Implements: REQ-038, TS-025 (steps 1 to 5, 7)
  - Operations: listPurchaseOrders, createPurchaseOrder, getPurchaseOrder, updatePurchaseOrder, submitPurchaseOrder, approvePurchaseOrder, rejectPurchaseOrder, cancelPurchaseOrder; getCompanySettings/updateCompanySettings (`poApprovalValue`).
  - Files/modules expected: `Domain/Purchasing/PurchaseOrder.cs`, `PurchaseOrderLine.cs`, `PurchaseOrderRules.cs` (pure transitions); `Application/Purchasing/PurchaseOrderService.cs` (commands; approval row and notifications as `AdjustmentService`/`ApprovalService`, templates `PurchaseOrderApprovalRequested`/`Decided`), `PurchaseOrderQueryService.cs` (TS-025.Q1); `ApprovalService.ListAsync` filtered to stock request types (OQ-58); endpoints.
  - Done when: BE-T-166, BE-T-168, BE-T-169 and BE-T-171 pass; BE-T-157 still passes.
- BE-073 [IMPLEMENTED 2026-12-13 15:11] @PH-2 @WB-2.1.1 Draft purchase order from a low-stock alert
  - Implements: REQ-038, TS-025 (step 6)
  - Operations: createPurchaseOrderFromAlert.
  - Files/modules expected: `PurchaseOrderService.CreateFromAlertAsync` (supplier, quantity and rate rules; existing draft returned with 200 through `ux_purchase_orders_company_source_alert`).
  - Done when: BE-T-170 passes.
- BE-074 [IMPLEMENTED 2026-12-14 12:30] @PH-2 @WB-2.1.2 Goods receipt: posting into lots and batches, open-quantity check under the PO lock, PO status; migration `Ms21GoodsReceipts`
  - Implements: REQ-079, REQ-024, REQ-032, TS-026 (steps 1 to 3)
  - Operations: createGoodsReceipt, listGoodsReceipts, getGoodsReceipt; getPurchaseOrder gains received/open quantities, code and barcode.
  - Files/modules expected: `Domain/Purchasing/GoodsReceipt.cs`, `GoodsReceiptLine.cs`, `ReceiptRules.cs` (pure); `Application/Purchasing/GoodsReceiptService.cs` (PO row lock, then `StockPostingService.PostAsync(Purchase, ReceiveLine…)` with `SourceType = goods-receipt`, key completed in the transaction); `GoodsReceiptQueryService.cs` (TS-026.Q1); endpoints; migration `Ms21GoodsReceipts`.
  - Done when: BE-T-173 to BE-T-177 pass; BE-T-108 and BE-T-110 still pass.
- BE-075 [IMPLEMENTED 2026-12-14 12:30] @PH-2 @WB-2.1.2 Delivery photos on a GRN
  - Implements: REQ-079, TS-026 (step 4)
  - Operations: uploadFile (`delivery-photo`), addGoodsReceiptPhotos.
  - Files/modules expected: purpose row in the `FileService` purposes table (images, 2 MB, renditions, `goods_receipts:create`); `goods_receipt_photos`; `OrphanFileCleanupJob` treats GRN photos as referenced.
  - Done when: BE-T-178 passes; BE-T-165 still passes.
- BE-076 [IMPLEMENTED 2026-12-14 15:45] @PH-2 @WB-2.1.3 Purchase bill: input GST per line, direct bill creates lots/batches, bill on a GRN records billed quantity and moves the lot to the bill rate, price history; migration `Ms21PurchaseBills`
  - Implements: REQ-039, REQ-031, REQ-079, TS-027 (steps 1 to 4), decisions D-1 (1) and (4)
  - Operations: createPurchaseBill.
  - Files/modules expected: `Domain/Purchasing/PurchaseBill.cs`, `PurchaseBillLine.cs`, `BillCostRule.cs` (pure); `Application/Purchasing/PurchaseBillService.cs` (snapshot of GSTIN, state and rates; direct: `PostAsync(Purchase, ReceiveLine…)`; on GRN: PO lock, billed checks, `SetHoldingCostAsync`; `IPriceHistoryWriter` with `PriceSource.Purchase`); `StockPostingService.SetHoldingCostAsync` (item lock, unit cost only, audited); migration `Ms21PurchaseBills`.
  - Done when: BE-T-179 to BE-T-184 pass; BE-T-115 still passes.
- BE-077 [IMPLEMENTED 2026-12-14 15:45] @PH-2 @WB-2.1.3 Bill reads, attachment and prefill from a GRN
  - Implements: REQ-039, TS-027 (step 5)
  - Operations: listPurchaseBills, getPurchaseBill, setPurchaseBillAttachment, getGoodsReceiptBillDraft, uploadFile (`purchase-bill`).
  - Files/modules expected: `PurchaseBillQueryService.cs` (TS-027.Q1); purpose `purchase-bill` (images 2 MB or PDF by `%PDF-` 5 MB, never parsed, `purchase_bills:create`); cleanup job reference; endpoints.
  - Done when: BE-T-185 passes.
- BE-078 [IMPLEMENTED 2026-12-16 10:00] @PH-2 @WB-2.1.4 Debit notes: return from the bill line's own lot or batch, tax reversed at the bill's rates; migration `Ms21PayablesAndReturns`
  - Implements: REQ-040, REQ-079, TS-028 (step 1), decision D-1 (3)
  - Operations: createDebitNote, listDebitNotes, getDebitNote.
  - Files/modules expected: `Domain/Purchasing/DebitNote.cs`, `DebitNoteLine.cs`; `Application/Purchasing/DebitNoteService.cs` (bill lock, `PostAsync(Return, IssueLine(pinned holding))`, `SourceType = debit-note`); migration `Ms21PayablesAndReturns` (all WB-2.1.4 tables, `payment_allocations` revoke).
  - Done when: BE-T-188 and BE-T-189 pass.
- BE-079 [IMPLEMENTED 2026-12-16 10:00] @PH-2 @WB-2.1.4 Supplier payments: full, partial, advance; allocation to bills under bill locks
  - Implements: REQ-040, TS-028 (steps 2 to 4)
  - Operations: createSupplierPayment, listSupplierPayments, getSupplierPayment, allocateSupplierPayment.
  - Files/modules expected: `Domain/Purchasing/SupplierPayment.cs`, `PaymentAllocation.cs`, `SupplierBalance.cs` (pure); `Application/Purchasing/SupplierPaymentService.cs`.
  - Done when: BE-T-186 (balances), BE-T-187, BE-T-190 and BE-T-191 pass.
- BE-080 [IMPLEMENTED 2026-12-16 10:00] @PH-2 @WB-2.1.4 Supplier ledger, payable ageing and bill PDF
  - Implements: REQ-040, TS-028 (steps 5 to 7)
  - Operations: getSupplierLedger, getPayableAgeing, getPurchaseBillPdf.
  - Files/modules expected: `Domain/Purchasing/PayableAgeing.cs` (pure buckets); `Application/Purchasing/SupplierLedgerService.cs` (TS-028.Q1, Q2); `PurchaseBillPdfService.cs` + port `IPurchaseBillPdfRenderer`; `Infrastructure/Pdf/PurchaseBillPdfRenderer.cs` (MigraDoc, as `InvoicePdfRenderer`).
  - Done when: BE-T-186 (ageing), BE-T-192 and BE-T-193 pass.
- BE-081 [IMPLEMENTED 2026-12-16 11:30] @PH-2 @WB-2.1.5 Milestone integration: purchasing journey, reconciliation, regression, demo
  - Implements: REQ-038, REQ-039, REQ-040, REQ-079, REQ-NFR-001, TS-029
  - Files/modules expected: `tests/Kalgee.IntegrationTests/Journeys/PurchasingJourneyTests.cs`; seed sample purchasing data; `docs/demo/MS-2.1.md`, `docs/demo/data/MS-2.1/` (original dummy data); fixes found by the regression.
  - Done when: BE-T-194 passes and the whole suite passes, including BE-T-073 to BE-T-075 over the new routes.

### MS-2.2 Sales invoicing (PH-2, full detail written 2026-12-17 09:00, waiting for G2)
Every item follows TS-030 to TS-034 and the "Shared rules for MS-2.2" there (permissions, numbering with the sequence row taken last, lock order, `SalesTotals`, idempotency, audit and offboarding); defaults OQ-65 to OQ-99 (WB-2.2.1 file). Pattern: application service method per use case (command or read query, SD-101), queries and indexes of tech spec 3.9 (SD-104). Code under `Domain/Sales`, `Application/Sales`, `Api/Endpoints/Sales*Endpoints.cs`, `CustomerEndpoints.cs`. Tests carry `[Trait("Scenario","BE-T-nnn")]` and `[Trait("Batch","WB-2.2.n")]`. Regenerate `apps/admin/src/api/schema.ts` from the contract in each batch.

- BE-082 [IMPLEMENTED 2026-12-17 14:00] @PH-2 @WB-2.2.1 Sales foundation: five modules, `SI` series with the company prefix, engine `SellableOn`, `SalesTotals` and the pure rules, migration `Ms22SalesInvoices`
  - Implements: REQ-041, REQ-043, REQ-085, TS-030 (shared rules, step 3), OQ-65 to OQ-70, OQ-74, OQ-76, OQ-83, OQ-98
  - Files/modules expected: `Domain/Access/ModuleCatalogue.cs` (`customers`, `sales_invoices`, `customer_receipts`, `sales_returns`, `delivery_challans`); `DocumentNumberService.NextAsync(seriesCode, printedPrefix, …)` (scope `SI:<company>`; `InvoiceNumber.Format` overflow → 422 `invoice-number-too-long`); `Domain/Stock/FefoAllocator.Allocate(…, sellableOn)` and `IssueLine.SellableOn` (`batch-expired` for a pinned expired batch); `Domain/Sales/SalesTotals.cs`, `SalesPlaceOfSupply.cs`, `InvoiceTypeRule.cs`, `MrpRule.cs`, `SalesInvoiceRules.cs` (pure); migration `Ms22SalesInvoices` (all 2.2.1 tables and indexes of 3.9, modules rows + plan enablement, grants, export/purge lists).
  - Done when: BE-T-195 and BE-T-200 pass; BE-T-106 to BE-T-114 (engine) and BE-T-148 still pass.
- BE-083 [IMPLEMENTED 2026-12-17 14:00] @PH-2 @WB-2.2.1 Customers (minimal record) and sellable products read
  - Implements: REQ-041, REQ-085, TS-030 (steps 1, 2), OQ-79, OQ-85
  - Operations: listCustomers, createCustomer, getCustomer, updateCustomer, listSellableProducts.
  - Files/modules expected: `Domain/Sales/Customer.cs`; `Application/Sales/CustomerService.cs` (GSTIN via `Gstin`, state from GSTIN or `gst_states`), `CustomerQueryService.cs` (TS-030.Q3), `SellableProductQueryService.cs` (TS-030.Q1, one grouped batch read per page, expired left out); endpoints.
  - Done when: BE-T-202 passes.
- BE-084 [IMPLEMENTED 2026-12-17 14:00] @PH-2 @WB-2.2.1 Sales invoice preview and create: FEFO per batch, no negative stock, place of supply, B2B/B2C, MRP rule, idempotent, device time
  - Implements: REQ-041, REQ-042, REQ-043, REQ-085, REQ-146, TS-030 (steps 4 to 6), OQ-71 to OQ-78, OQ-80 to OQ-84
  - Operations: previewSalesInvoice, createSalesInvoice.
  - Files/modules expected: `Domain/Sales/SalesInvoice.cs`, `SalesInvoiceLine.cs`, `SalesInvoiceCharge.cs`; `Application/Sales/SalesInvoiceService.cs` (steps 5a to 5g in one transaction: references, snapshots, place of supply, type, `StockPostingService.PostAsync(Sale, IssueLine… SellableOn)` with `SourceType = sales-invoice`, split per batch, `SalesTotals`, number last, key completed in the transaction; preview runs the same rules read-only); problem codes in `ProblemCodes.cs` with `lineIndex`.
  - Done when: BE-T-196 to BE-T-201 pass; BE-T-110 (engine concurrency) still passes.
- BE-085 [IMPLEMENTED 2026-12-17 14:00] @PH-2 @WB-2.2.1 Invoice reads and cancel
  - Implements: REQ-041, TS-030 (steps 7, 8), OQ-69
  - Operations: listSalesInvoices, getSalesInvoice, cancelSalesInvoice.
  - Files/modules expected: `SalesInvoiceQueryService.cs` (TS-030.Q2); `SalesInvoiceService.CancelAsync` (invoice row lock, same-day and no-receipt/no-credit-note checks, `Return` + `IncreaseLine` per line with `SourceType = sales-invoice-cancel`); endpoints.
  - Done when: BE-T-203 passes.
- BE-086 [IMPLEMENTED 2026-12-17 22:00] @PH-2 @WB-2.2.2 GST invoice PDF (A4 and thermal), branding settings, UPI QR, bank details; migration `Ms22InvoiceDocuments`
  - Implements: REQ-042, REQ-NFR-007, TS-031 (steps 1 to 5, 9), OQ-84, OQ-89 to OQ-91
  - Operations: getSalesInvoicePdf; getCompanySettings/updateCompanySettings (`invoiceTerms`, `upiId`, `printBankOnInvoice`).
  - Files/modules expected: `Application/Sales/SalesInvoiceDocumentService.cs` (`SalesDocumentModel` from stored values, bank number through `ISecretStore` with `secret-used` purpose `invoice-pdf`, UPI URI); port `ISalesDocumentRenderer`; `Infrastructure/Pdf/SalesDocumentPdfRenderer.cs` (MigraDoc, A4 and 80 mm, QR through `IBarcodeRenderer`); `AmountInWords` reused (move to `Domain/Documents` if shared, no behaviour change); `CompanySettings` fields + validator; migration `Ms22InvoiceDocuments`.
  - Done when: BE-T-204 to BE-T-207 pass; BE-T-192 still passes.
- BE-087 [IMPLEMENTED 2026-12-17 22:00] @PH-2 @WB-2.2.2 Share links, anonymous shared PDF, WhatsApp/SMS targets and email without provider keys
  - Implements: REQ-042, TS-031 (steps 6 to 8), OQ-88
  - Operations: createInvoiceShareLink, listInvoiceShareLinks, revokeInvoiceShareLink, emailSalesInvoice, getSharedInvoice.
  - Files/modules expected: `Domain/Sales/InvoiceShareLink.cs`, `ShareMessage.cs` (pure: message ≤ 300, `wa.me` URL, `sms:` URI, encoding); `Application/Sales/InvoiceShareService.cs` (CSPRNG token, SHA-256 hash, `Share:PublicBaseUrl` option validated at start-up); `SharedInvoiceLookup` (`[AllowCrossTenantQuery("share token lookup by hash")]`, returns company and invoice id only, then the request runs in that tenant scope); `EmailTemplate.InvoiceShare` + sender name and reply-to in `SmtpEmailSender`; rate-limit policies `shared-document` (30/min per IP) and `invoice-email` (200/day per company); `SharedDocumentEndpoints.cs` (anonymous, security headers of TS-031 step 8).
  - Done when: BE-T-208 and BE-T-209 pass; BE-T-073 covers the token route (uniform 404 for another company's token is impossible by design: the token decides the tenant).
- BE-088 [IMPLEMENTED 2026-12-18 20:00] @PH-2 @WB-2.2.3 Customer receipts with allocation, settle from advance, automatic receipt of a cash bill; migration `Ms22Receivables`
  - Implements: REQ-044, TS-032 (steps 1 to 4), OQ-80, OQ-92
  - Operations: createCustomerReceipt, listCustomerReceipts, getCustomerReceipt, allocateCustomerReceipt; createSalesInvoice (`payment`, cash bills); getSalesInvoice and listSalesInvoices gain outstanding, paid amount, receipts, `open`/`paid` filters; getCustomer gains `balance`.
  - Files/modules expected: `Domain/Sales/CustomerReceipt.cs`, `ReceiptAllocation.cs`, `CustomerBalance.cs` (pure); `Application/Sales/CustomerReceiptService.cs` (invoices locked in id order, then the receipt, then `RCT`); `SalesInvoiceService` cash-bill receipt after the `SI` number; migration `Ms22Receivables` (`receipt_allocations` revoke update/delete).
  - Done when: BE-T-210 (balances), BE-T-211, BE-T-212 and BE-T-213 pass.
- BE-089 [IMPLEMENTED 2026-12-18 20:00] @PH-2 @WB-2.2.3 Customer ledger, receivable ageing and turnover
  - Implements: REQ-044, REQ-086 (groundwork), TS-032 (steps 5 to 7), OQ-93, OQ-94
  - Operations: getCustomerLedger, getReceivableAgeing, getSalesTurnover.
  - Files/modules expected: `Domain/Sales/ReceivableAgeing.cs` (pure, buckets shared with `PayableAgeing`); `Application/Sales/CustomerLedgerService.cs` (TS-032.Q1, Q2), `SalesTurnoverService.cs` (TS-032.Q3).
  - Done when: BE-T-210 (ageing), BE-T-214 and BE-T-215 pass.
- BE-090 [IMPLEMENTED 2026-12-18 20:00] @PH-2 @WB-2.2.3 Offline invoice sync endpoint
  - Implements: REQ-146, TS-032 (steps 8, 9), OQ-86, OQ-87
  - Operations: syncSalesInvoices; getSalesInvoice shows `deviceCreatedAt`, `source`, `provisionalNumber`.
  - Files/modules expected: `Domain/Sales/DeviceTimeRule.cs` (pure), `SyncItemResult.cs`; `Application/Sales/SalesSyncService.cs` (item by item, own transaction each, `clientId` replay through `ux_sales_invoices_company_client`, race loser reads the winner, 422 mapped to conflict or rejected); endpoint `SyncEndpoints.cs`.
  - Done when: BE-T-216 and BE-T-217 pass.
- BE-091 [IMPLEMENTED 2026-12-19 12:00] @PH-2 @WB-2.2.4 Credit notes: stock back to the same batch, pro-rata reversal at stored rates, type inherited, PDF; migration `Ms22ReturnsAndChallans`
  - Implements: REQ-045, TS-033 (step 1), OQ-95
  - Operations: createCreditNote, listCreditNotes, getCreditNote, getCreditNotePdf.
  - Files/modules expected: `Domain/Sales/CreditNote.cs`, `CreditNoteLine.cs`, `CreditNoteReversal.cs` (pure, as `DebitNote`); `Application/Sales/CreditNoteService.cs` (invoice lock, `PostAsync(Return, IncreaseLine…)` for restocked lines, `SourceType = credit-note`, `CN` last); renderer variant; migration `Ms22ReturnsAndChallans` (all 2.2.4 tables and FKs).
  - Done when: BE-T-218, BE-T-219 and BE-T-220 pass.
- BE-092 [IMPLEMENTED 2026-12-19 12:00] @PH-2 @WB-2.2.4 Delivery challans, invoice from a challan, return of unsold stock, PDF
  - Implements: REQ-088, TS-033 (steps 2 to 4), OQ-96
  - Operations: createDeliveryChallan, listDeliveryChallans, getDeliveryChallan, returnDeliveryChallanStock, getDeliveryChallanPdf; createSalesInvoice (`deliveryChallanId`, lines with `deliveryChallanLineId`, no stock posting).
  - Files/modules expected: `Domain/Sales/DeliveryChallan.cs`, `DeliveryChallanLine.cs`, `ChallanRules.cs` (pure); `Application/Sales/DeliveryChallanService.cs` (`Issue` with `SellableOn`, `SourceType = delivery-challan`; returns `IncreaseLine`, `SourceType = delivery-challan-return`); `SalesInvoiceService` challan path (challan row lock first).
  - Done when: BE-T-221 and BE-T-222 pass.
- BE-093 [IMPLEMENTED 2026-12-19 12:00] @PH-2 @WB-2.2.4 B2B/B2C sales tax summary and the switched-off 6-digit HSN hook
  - Implements: REQ-045, REQ-087 (hook only), TS-033 (steps 5, 6), OQ-97
  - Operations: getSalesTaxSummary.
  - Files/modules expected: `Application/Sales/SalesTaxSummaryService.cs` (TS-033.Q1); `Domain/Sales/HsnDigitsPolicy.cs` (pure); port `IHsnRequirement` + `NoSixDigitHsnRequirement` registered; called in invoice and challan creation.
  - Done when: BE-T-223 and BE-T-224 pass.
- BE-094 [NEW 2026-12-17 09:00] @PH-2 @WB-2.2.5 Milestone integration: sales journey, reconciliation, regression, sample data, demo
  - Implements: REQ-041 to REQ-045, REQ-088, REQ-146, REQ-NFR-001, TS-034
  - Files/modules expected: `tests/Kalgee.IntegrationTests/Journeys/SalesJourneyTests.cs`; `tools/DevSeed/SalesSampleSeeder.cs` (customers, invoices of each bill type, a receipt, a credit note, an open challan; skipped when the company has invoices; `DevSeedTests` extended); `docs/demo/MS-2.2.md`, `docs/demo/data/MS-2.2/` (original dummy data); fixes found by the regression.
  - Done when: BE-T-225 passes and the whole suite passes, including BE-T-073 to BE-T-075 over the new routes.

## 2. Coding standards
Base: `stack-dotnet` and `stack-postgresql` profiles. Project-specific rules (each traces to an `SD` decision):
- **Layers (SD-100):** endpoints live in `Kalgee.Api/Endpoints/<Feature>Endpoints.cs` as minimal-API route groups under `/v1`; they validate (FluentValidation endpoint filter), call **one** application service method and map the result. No business logic, no `DbContext` in endpoints.
- **Use cases (SD-101):** one application service per feature (`StaffService`, `CompanyService`, `StockPostingService`, …) with one method per use case; services depend on `IAppDbContext` and small interfaces owned by Application. No MediatR, no command/query handler classes, no generic repository over EF (EF `DbSet` is the repository, SD preference `repository-via-efcore`).
- **Validation:** one FluentValidation validator per request DTO; business rules that need data (uniqueness, grant ceiling, stock) live in the service or domain and throw typed errors mapped to problem codes in one place (`ProblemCodes.cs`).
- **Data access (SD-103, SD-104):** `AsNoTracking` for reads; projections to DTOs with `Select`; no lazy loading; raw SQL only through `FromSql`/`ExecuteSql` with interpolated parameters (the stock lock query is the only planned case in PH-1); every new query is listed in the tech spec index table; money `numeric(18,2)`, unit cost `numeric(18,4)`, quantity `numeric(18,3)`; times `timestamptz` from `IClock`.
- **Tenancy (SD-105):** tenant entities implement `ITenantOwned`; never set `CompanyId` by hand; `IgnoreQueryFilters` only in classes marked `[AllowCrossTenantQuery("reason")]`.
- **Stock (SD-106):** quantities change only through `StockPostingService`; domain setters for quantities are `internal`.
- **API (SD-107):** paged lists via `PageRequest`/`PageResult<T>`; sort fields from a per-query whitelist; creates accept `Idempotency-Key` through `IdempotencyFilter`; edits require `version`; route ids named `{xxxId}` (the cross-tenant suite relies on it).
- **Cross-cutting (SD-110):** Serilog structured logging with the redaction policy; `ILogger<T>` message templates (no string interpolation); async with `CancellationToken` everywhere; options pattern for configuration (`AuthOptions`, `FileStorageOptions`, `IdempotencyOptions`).
- **Tests:** xUnit, `Method_Scenario_ExpectedResult`, `[Trait("Scenario","BE-T-nnn")]`; integration tests use `WebApplicationFactory` + Testcontainers PostgreSQL 17 and a fake `IClock`; NSubstitute only at boundaries (email, clock, file storage). New test dependencies are reported by the builder.
- **Coding discipline:** smallest complete change; shortcuts marked `shortcut(<ID>)`.

## 3. Technical flow
Request lifecycle (TS-001 step 2): forwarded headers → Serilog request log → exception handler → HTTPS/HSTS → security headers → CORS → rate limiter (`login`, `forgot`, `reset`; per-company fair use from WB-1.2.2) → JWT authentication → `SessionValidationMiddleware` (revoked or idle → 401) → `TenantResolutionMiddleware` (`ITenantContext` from `cid`) → authorization (fallback authenticated; `perm:<module>:<action>`, `CompanyAdmin`, `SuperAdmin`) → endpoint filters (validation → idempotency) → endpoint → application service → `AppDbContext` (global filter; interceptors: audit columns → tenant guard → audit log) → PostgreSQL. Errors are typed exceptions → problem details in the global handler. Writes that span several aggregates (stock postings, company suspension with session revocation, idempotent creates) run in one explicit transaction opened by the service (idempotency record written in the same transaction).

## 4. Code review guidelines
- BE-REV-001 Layer rules hold (SD-100): Domain has no framework references, Application does not reference Infrastructure/Api, endpoints contain no business logic or `DbContext`; architecture tests green.
- BE-REV-002 Use cases are application service methods; no MediatR, CQRS handlers, or generic repositories (SD-101, developer decision).
- BE-REV-003 Every request DTO has a FluentValidation validator; every error leaves through the global handler as problem+json with a `code` from `ProblemCodes` (SD-107).
- BE-REV-004 EF use: `AsNoTracking` reads, DTO projections, no lazy loading, no N+1, raw SQL parameterised only; migrations reviewed as SQL and reversible (SD-103, SD-104).
- BE-REV-005 Every new query appears in the tech spec index table with its index; index names `ix_`/`ux_`, `company_id` first on tenant tables (SD-104).
- BE-REV-006 Every tenant table has `company_id` and implements `ITenantOwned`; no `IgnoreQueryFilters` outside `[AllowCrossTenantQuery]` classes; referenced ids resolved through filtered sets (SD-105, SEC-003).
- BE-REV-007 Every list is paged (max 100) with whitelisted sort; every create accepts `Idempotency-Key` (required on stock postings, approvals, payments); edits require `version`; all routes under `/v1` (SD-107, REQ-NFR-009).
- BE-REV-008 Generated OpenAPI matches `docs/api-contract.yaml` for touched operations; nothing implemented that the contract lacks.
- BE-REV-009 No breaking change (removed field, changed type or status code, new required input) to any `/v1` operation; the mobile app (PH-6) cannot be force-updated; breaking changes need a new version and the developer's decision.
- BE-REV-010 Money `numeric(18,2)`, quantities `numeric(18,3)`, `timestamptz` UTC from `IClock`, never client clock for server times.
- BE-REV-011 Stock quantities change only through `StockPostingService`; item rows locked in id order before any read of holdings (SD-106).
- BE-REV-012 Async all the way with `CancellationToken`; no `.Result`/`.Wait()`; no swallowed exceptions.
- BE-REV-013 Coding discipline: no speculative options or code; shortcuts marked and reported.
- BE-REV-014 Every endpoint has an explicit policy (`RequirePermission`, `RequireCompanyAdmin`, `RequireSuperAdmin` or `AllowAnonymous` with a rate-limit policy); the `x-permission`/`x-auth` of the contract matches (SEC-BE-006).
- BE-REV-015 Passwords, tokens and reset links follow SEC-BE-001 to SEC-BE-005 (Argon2id parameters, HS256 pinned, hashed refresh/reset tokens, rotation and revocation points).
- BE-REV-016 Audit: changed entities are `IAudited`; sensitive properties `[AuditMasked]`; audit written in the same transaction (SEC-005).
- BE-REV-017 Logs carry no passwords, tokens, keys, full email/mobile, bank or salary data; redaction policy covers new DTO properties (SEC-006).
- BE-REV-018 Responses are DTOs from an allow-list (never entities); no `passwordHash`, token hashes or secret values in any response; no stack traces outside Development (SEC-BE-008).
- BE-REV-019 Uploads: type by content, size limit per purpose, random storage key outside the web root, downloads with `nosniff` and `Content-Disposition` (SEC-BE-013).
- BE-REV-020 Security headers, CORS allow-list, cookie flags and rate-limit policies match SEC-010 to SEC-013; no `AllowAnyOrigin` with credentials.
- BE-REV-021 Database access uses the least-privileged application role; append-only triggers on `audit_log` and `stock_movements` are not bypassed (SEC-BE-009).
- BE-REV-022 Platform endpoints refuse impersonation tokens; impersonated changes are attributed to the Super Admin (SEC-008).
- BE-REV-023 From MS-1.2: webhooks verify signatures on the raw body and deduplicate events; secrets go only through the secret store (AES-256-GCM, masked, access logged); imports enforce size/row/zip limits and exports neutralise formulas; outbound calls only through named `HttpClient`s with fixed provider hosts (SEC-BE-011, SEC-BE-012, SEC-BE-014, SEC-015).
- BE-REV-024 Jobs, webhook and export code that crosses tenants is on the reasoned `AllowCrossTenantQuery` list; limit checks run inside the creating transaction under the company lock; only the retention job reads the purge connection (SEC-BE-015, SEC-BE-016).
- BE-REV-025 From MS-1.3: a company secret scope comes only from `SecretScopes.Company(requestContext.CompanyId)`, never from a route or body value; secret values never appear in a DTO, log, audit detail or export; a key is replaced or cleared, never read back (SEC-BE-012, SEC-BE-017).
- BE-REV-026 Every new tenant table is in the `CompanyExportReader` allow-list (or listed as excluded with a reason), in the `CompanyPurger` delete list and in the purge-role grant of its migration; BE-T-148 fails otherwise.
- BE-REV-027 Imports and exports go only through registered definitions; a definition calls its master service rules (validation, uniqueness, permissions) and never writes tables directly; untrusted cell text is never evaluated, logged in full or used in a file path (SEC-BE-014, SEC-BE-018).
- BE-REV-028 From MS-1.4: quantities change only in `StockPostingService` (architecture test green); item rows are locked in id order before holdings are read; every posting route requires `Idempotency-Key` and completes it in the posting transaction; quantities respect the unit's decimals; costs on a reduce come from the holdings, never from the request (SD-106, SEC-BE-019).
- BE-REV-029 Approvals: approve and reject are Company Admin only, decided once by a conditional update with `version`; the approval value is read on the server; wastage takes the adjustment path; every decision and failure is audited; approval notifications are added before the save of the same transaction, recipients come from the request's company only, and `SendEmailsAsync` is called only after the commit (SEC-BE-020; CHG-103).
- BE-REV-030 Products: rates written only by `ProductService`, `ProductTaxRates` and `ProductTaxService`, each change of a product's own rates in `tax_rate_changes`; propagation is one set update; plan limit checked under the company lock for every create path (API and import); compliance validated only against the seeded profile fields (TS-016).
- BE-REV-031 Files, barcodes and PDFs: upload purposes come from one table (type by content, size, permission per purpose); images decoded with the pixel limit; design PDFs never parsed; barcode and label PDF requests capped; no product text rendered as markup (SEC-BE-021).
- BE-REV-032 MS-1.4 tables: `stock_movements` and `price_history` revoked for update/delete/truncate with the trigger; CHECKs as in tech spec 3.7; every new tenant table in export, purge and purge grant (BE-REV-026); jobs that cross tenants only list companies and then run in the company's scope (SEC-BE-022).
- BE-REV-033 From MS-2.1: stock moves only through `StockPostingService` (GRN and direct bill `Purchase`, debit note `Return` with the pinned holding); a bill on a GRN posts no stock; holding cost changes only through `SetHoldingCostAsync`; the document row is locked before any open/billed/returned/outstanding check and before the engine's item locks; quantity CHECKs on PO, GRN and bill lines are in the migration (TS-025 shared rules, D-1, SEC-BE-023).
- BE-REV-034 Money and tax: `TaxCalculator` and `PlaceOfSupply.Decide` only (no second tax formula); rates and amounts stored per line at save and never recomputed on read; amounts rounded per line to paise; rates checked against the tax master; supplier GSTIN and state snapshotted on the bill (TS-027 step 1, SEC-BE-024).
- BE-REV-035 Purchasing endpoints: `x-permission` of the contract on each route (five purchasing modules), approve/reject Company Admin only; `Idempotency-Key` required on submit, approve, GRN, bill, debit note, payment and allocation and completed in the transaction; `listApprovals` response unchanged (stock requests only); every new table in export, purge and purge grant (SEC-BE-023, SEC-BE-024, SEC-BE-025, BE-REV-026).
- BE-REV-036 From MS-2.2: sales stock moves only through `StockPostingService` (`Sale` with `SellableOn` for invoices, `Issue` for challans, `Return` + `IncreaseLine` to the stored batch for cancel, credit notes and challan returns); an invoice from a challan posts no stock; lock order document rows → item locks → number sequence row last (`SI` before `RCT`); quantity CHECKs (`returned_qty`, `invoiced_qty + returned_qty`) in the migration; the sync path calls the same `SalesInvoiceService` code, never a copy (TS-030 shared rules, SEC-BE-026).
- BE-REV-037 Sales money and tax: `SalesTotals` → `TaxCalculator` and `PlaceOfSupply.Decide` only; product rate and tax type read at save, never from the request; every rate, amount, buyer and seller snapshot, batch, expiry, MRP and HSN stored on the line and never recomputed; no edit path for a saved invoice; MRP and B2B rules enforced on the server; client totals ignored; numbers only from `DocumentNumberService` (SEC-BE-027).
- BE-REV-038 Share and sync surfaces: share tokens from the CSPRNG, stored only as SHA-256, compared by hash lookup, never logged, never in another response than the create; the anonymous route sets no-store, noindex and no-referrer, runs in the tenant of the stored row and answers every failure with the same 404; links built from `Share:PublicBaseUrl`, never the request host; email text from the fixed template only; sync items processed in order with `clientId` uniqueness, device time only stored as data (SEC-BE-028, SEC-BE-029).
- Security items: see `security.md` sections "Cross-cutting", "Backend" and "Platform and abuse controls".

## 5. Unit test scenarios
Unit = Domain/Application without database; integration = WebApplicationFactory + PostgreSQL container. AC = acceptance criterion of the named batch.

| ID | Target | Scenario | Expected | Covers |
|----|--------|----------|----------|--------|
| BE-T-001 | Architecture | layer references; MediatR/handler types | Domain refs only BCL; Application not → Infrastructure/Api; none found | BE-001 |
| BE-T-002 | Migrations (int.) | apply all migrations to an empty database | success; all tables and columns snake_case | BE-002 |
| BE-T-003 | AuditColumnsInterceptor (int.) | create and update with client-sent `createdAt` | server times from fake clock, client value ignored; `created_by` = user | BE-002 |
| BE-T-004 | Concurrency (int.) | PATCH with stale `version` | 409 `conflict-version`, row unchanged | BE-002 |
| BE-T-005 | Tenant filter (int.) | rows of companies A and B, query as A | only A rows (AC WB-1.1.1 #2) | BE-003 |
| BE-T-006 | TenantGuardInterceptor (int.) | modify/delete a B row with tenant A | `CrossTenantWriteException`, nothing saved | BE-003 |
| BE-T-007 | TenantGuardInterceptor (unit) | add entity with `CompanyId` = B under tenant A | `company_id` set to A | BE-003 |
| BE-T-008 | Tenant context (int.) | query a tenant set with no tenant (anonymous path) | `TenantContextMissingException`, 500 not data | BE-003 |
| BE-T-009 | /health (int.) | DB up / container stopped | 200 healthy / 503 unhealthy | BE-004 |
| BE-T-010 | Exception handler (int.) | endpoint throws unexpected exception (Production env) | 500 problem+json, `traceId`, no stack trace | BE-004 |
| BE-T-011 | Validation (int.) | invalid body | 400 `validation-failed` with `errors` per field | BE-004 |
| BE-T-012 | Contract (int.) | compare generated OpenAPI with `docs/api-contract.yaml` | implemented operations match paths, schemas, status codes | BE-004 |
| BE-T-013 | Paging (int.) | list endpoint without paging params | page 1, pageSize 25, `totalCount`, `hasNextPage` (AC WB-1.1.1 #4) | BE-005 |
| BE-T-014 | Paging (unit) | pageSize 101; page 0 | 400 | BE-005 |
| BE-T-015 | Sort (unit) | sort on a non-whitelisted field | 400 | BE-005 |
| BE-T-016 | Idempotency (int.) | same create twice with one key | one record; second response = first status and body (AC WB-1.1.1 #5) | BE-005 |
| BE-T-017 | Idempotency (int.) | same key, different body | 422 `idempotency-key-reused` | BE-005 |
| BE-T-018 | Idempotency (int.) | two concurrent requests, same key | one 201; the other 409 `idempotency-in-progress` or a replay; one record | BE-005 |
| BE-T-019 | Idempotency (int.) | same key used by two different users | two independent records | BE-005 |
| BE-T-020 | Run kit (smoke) | fresh clone, `start.cmd` | `/health` and admin shell answer within 2 minutes (AC WB-1.1.1 #1) | BE-006 |
| BE-T-021 | Argon2idPasswordHasher (unit + int.) | hash and verify; read `users` table | PHC `$argon2id$` string; verify true/false; no plaintext (AC REQ-NFR-002 #2) | BE-007 |
| BE-T-022 | EmailAddress / MobileNumber (unit) | " A@B.com ", "9800000000", "+91 98000 00000", "12345" | "a@b.com", "+919800000000" twice, invalid | BE-007 |
| BE-T-023 | Users (int.) | second user with same email / mobile | 409 `email-taken` / `mobile-taken` | BE-007 |
| BE-T-024 | AuthService (int.) | login with mobile + password | 200, access token with `sid`/`cid`/`rk`, session row (AC WB-1.1.2 #1) | BE-008 |
| BE-T-025 | AuthService (int.) | wrong password; unknown identifier | identical 401 `invalid-credentials` bodies | BE-008 |
| BE-T-026 | Lockout (int.) | 5 failures, then 6th with correct password; after 15 min (fake clock) | 429 `login-locked` with `Retry-After` (AC WB-1.1.2 #2); later 200 | BE-008 |
| BE-T-027 | AuthService (int.) | login of a deactivated user, or of an invited user | deactivated: 403 `account-inactive` (AC REQ-001 #3); invited with no password yet: 401 `invalid-credentials` (no enumeration, SEC-BE-002), 403 only once a password is proven | BE-008 |
| BE-T-028 | Refresh (int.) | refresh rotates; reuse old token after 10 s | new pair; reuse → 401 and session revoked; reuse within 10 s → 409 `refresh-race` | BE-008 |
| BE-T-029 | Web cookie (int.) | web login; refresh with cookie with/without `X-Requested-With` | cookie HttpOnly, Secure, SameSite=Strict, Path=/v1/auth, no body token; without header 403 | BE-008 |
| BE-T-030 | Security events (int.) | login, failed login, lockout, logout | audit/security entries without password or token; log sink has masked identifier | BE-008 |
| BE-T-031 | SessionService (int.) | two sessions, logout-all | both refresh tokens 401 (AC WB-1.1.2 #3) | BE-009 |
| BE-T-032 | Idle timeout (int.) | last activity 31 min ago (fake clock); API call and refresh | 401 `session-expired`, session revoked (AC WB-1.1.2 #4, server side) | BE-009 |
| BE-T-033 | Devices (int.) | mobile login with device name + push token; list; logout that session | device listed by name; `push_token` null after logout (AC WB-1.1.2 #5) | BE-009 |
| BE-T-034 | SessionService (int.) | revoke another user's session id | 404 | BE-009 |
| BE-T-035 | DeviceService (int.) | same push token registered by a second session | token only on the second session | BE-009 |
| BE-T-036 | SessionValidationMiddleware (int.) | revoke session, reuse its unexpired access token | 401 on the next request (cache evicted) | BE-009 |
| BE-T-037 | PasswordService (int.) | forgot for unknown and known identifier | both 202; email only for the known active user | BE-010 |
| BE-T-038 | PasswordService (int.) | reset with valid token | new password works, old refused, all sessions revoked (AC REQ-002 #2) | BE-010 |
| BE-T-039 | PasswordService (int.) | expired, used or unknown token | 400 `invalid-reset-token` | BE-010 |
| BE-T-040 | PasswordService (int.) | change password wrong current / right current | 422 `invalid-current-password` / 204 and other sessions revoked, current kept | BE-010 |
| BE-T-041 | Permissions (int.) | staff role `staff:view` only; GET, POST, PATCH, deactivate staff | GET 200; others 403 (AC WB-1.1.3 #1 on `staff`) | BE-011 |
| BE-T-042 | RoleService (int.) | Company Admin role without `export`; create staff role with `export` | 422 `permission-not-grantable` listing it (AC WB-1.1.3 #2) | BE-011 |
| BE-T-043 | PermissionSet (unit) | union of two roles; ceiling intersection after admin role reduced | effective = union ∩ admin set | BE-011 |
| BE-T-044 | PermissionService (int.) | change a role, call again at once | new permissions apply on the next request | BE-011 |
| BE-T-045 | Policies (int., generated) | for every endpoint with `x-permission`, a user lacking exactly that action | 403 | BE-011 |
| BE-T-046 | Policies (int.) | staff and Company Admin call `/v1/platform/*`; anonymous calls a protected route | 403; 401 | BE-011 |
| BE-T-047 | AdminRoleService (int.) | Super Admin CRUD; Company Admin calls it; admin role without `staff:create` | works; 403; that Company Admin gets 403 on createStaff | BE-012 |
| BE-T-048 | StaffService (int.) | create staff | status invited, invite email in Mailpit fake, audit entry; login before set-password 403 | BE-013 |
| BE-T-049 | StaffService (int.) | deactivate an active staff member with 2 sessions | sessions revoked; sign-in refused (AC REQ-001 #3); activate restores | BE-013 |
| BE-T-050 | StaffService (int.) | Company Admin deactivates self; assigns a role id of company B | 422; 404 | BE-013 |
| BE-T-051 | AuditInterceptor (int.) | create then edit a staff user | entries with actor, time, old and new values (AC WB-1.1.3 #3) | BE-014 |
| BE-T-052 | AuditInterceptor (int.) | change a password / token hash | value shown as `***` | BE-014 |
| BE-T-053 | Audit trigger (int.) | `UPDATE`/`DELETE` on `audit_log` via SQL | exception, row unchanged | BE-014 |
| BE-T-054 | AuditQueryService (int.) | query as company A; range > 366 days | no B entries; 400 | BE-014 |
| BE-T-055 | FileService (int.) | 1.5 MB PNG; 3 MB PNG; EXE renamed .png | 201; 413 with `maxBytes`; 415 | BE-015 |
| BE-T-056 | Files (int.) | company A downloads a company-B file | 404 | BE-015 |
| BE-T-057 | ProfileService (int.) | PATCH /me name and photo | updated, audit entry; email not changeable here | BE-015 |
| BE-T-058 | Gstin (unit) | `27AAPFU0939F1ZV`, `24AAAAA0000A1Z8`, `24AAAAA0000A1Z5` (bad checksum), bad format, state 00/40, lower-case input | valid, valid, invalid, invalid, invalid, normalised | BE-016 |
| BE-T-059 | CompanyService (int.) | second company with the same GSTIN / same PAN | 409 `gstin-taken` (AC WB-1.1.4 #1) / 409 `pan-taken` (AC REQ-006 #2) | BE-016 |
| BE-T-060 | CompanyService (int.) | invalid GSTIN format | 400 with error on `gstin`, no row (AC WB-1.1.4 #2, REQ-085 #1) | BE-016 |
| BE-T-061 | Pan (unit) | PAN not equal to GSTIN chars 3-12 | invalid (OQ-T5) | BE-016 |
| BE-T-062 | CompanyStatusService (int.) | suspend active company; login of its user; reactivate | Suspended + history row (AC REQ-005 #2); 403 `company-suspended`; back to active | BE-016 |
| BE-T-063 | CompanyService (int.) | Super Admin corrects GSTIN; Company Admin token calls updateCompany | audit old/new (AC REQ-006 #3); 403 | BE-016 |
| BE-T-064 | CompanyService (int.) | soft-delete; list; new company with the deleted GSTIN | hidden; 409 `gstin-taken` | BE-016 |
| BE-T-065 | Company (unit) | GSTIN 24… | `state_code` 24 | BE-016 |
| BE-T-066 | CompanyAdminService (int.) | second Admin; two concurrent creates | 409 `company-admin-exists` (AC WB-1.1.4 #3); exactly one created | BE-017 |
| BE-T-067 | CompanyAdminService (int.) | reset credentials, then login with old password | refused (AC REQ-005 #3); sessions revoked; reset email sent | BE-017 |
| BE-T-068 | ImpersonationService (int.) | login-as, edit a staff user | audit `actor` = Super Admin, `via_impersonation`, company id (AC WB-1.1.4 #4) | BE-018 |
| BE-T-069 | ImpersonationService (int.) | token after 30 min; refresh attempt; end | 401; no refresh token; session revoked | BE-018 |
| BE-T-070 | Policies (int.) | impersonation token calls `/v1/platform/companies`; Company Admin starts impersonation | 403; 403 | BE-018 |
| BE-T-071 | UsageService (int.) | company with 3 users and 2 files | users 3, storage = sum of sizes, products 0 | BE-018 |
| BE-T-072 | Reference (int.) | list GST states | contains 24 Gujarat and 27 Maharashtra; paged | BE-019 |
| BE-T-073 | CrossTenantSuite (int.) | every id route with A token and B ids; lists with A token | 404/403; no B ids (AC WB-1.1.5 #2) | BE-020 |
| BE-T-074 | MobileReadinessTests | contract scan | `/v1` paths, paged lists, `Idempotency-Key` on creates, device fields on login, push-token ops (AC WB-1.1.5 #3) | BE-020 |
| BE-T-075 | Backward compatibility (CI) | oasdiff current vs approved contract | no breaking change in `v1` | BE-020 |
| BE-T-076 | PlanService (int.) | plan with weekly, monthly, yearly cycles | each with price, trial days, limits (AC REQ-008 #1) | BE-021 |
| BE-T-077 | Subscription (unit) | upgrade mid-cycle | new limits at once, event in history (AC WB-1.2.1 #2) | BE-022 |
| BE-T-078 | Expiry job (int., fake clock) | monthly plan ending today, 3 grace days, run on day 4 | company Suspended, users cannot sign in (AC WB-1.2.1 #1) | BE-023 |
| BE-T-079 | LimitService (int.) | plan with 5 staff, create the 6th | 422 `plan-limit-reached` with limit and upgrade hint (AC WB-1.2.2 #1) | BE-024 |
| BE-T-080 | Rate limiting (int.) | company A over its rate, company B calls | A 429, B 200 (AC WB-1.2.2 #2) | BE-025 |
| BE-T-081 | Reminder job (int.) | subscription expiring in 3 days; email preference off | in-app + email (AC WB-1.2.2 #3); in-app only (AC REQ-123 #2) | BE-026 |
| BE-T-082 | Invoice numbering (unit) | consecutive numbers, FY reset, > 16 chars | consecutive, reset, refused | BE-027 |
| BE-T-083 | Webhook (int.) | valid signature; wrong signature; duplicate event | paid + renewed (AC WB-1.2.3 #1); 400 + logged (#2); processed once | BE-065 |
| BE-T-084 | Dashboard (int.) | 10 companies, 7 active, 3 expired | 10 / 7 / 3; expiring-soon list (AC REQ-013) | BE-029 |
| BE-T-085 | Announcements (int.) | maintenance notice, Company Admin signs in, dismisses | shown until dismissed (AC WB-1.2.3 #3) | BE-030 |
| BE-T-086 | Global categories (int.) | Food profile category used by a company | fields of the FSSAI profile returned (AC REQ-015) | BE-031 |
| BE-T-087 | Secret store (int.) | save key, read settings, read DB directly | masked last 4; no clear text in DB (AC REQ-016 #1, REQ-NFR-008 #1) | BE-032 |
| BE-T-088 | Platform audit (int.) | Super Admin actions in a company, filter by company | each listed with time and user (AC REQ-004 #2) | BE-033 |
| BE-T-089 | Offboarding (int., fake clock) | export finishes; retention date not reached / reached | download available; no deletion / deletion (AC WB-1.2.3 #4) | BE-034 |
| BE-T-090 | Journey (int.) | trial → active → expiring → expired → suspended; payment renews | as described in WB-1.2.4 | BE-035 |
| BE-T-091 | CompanyProfile (int.) | Company Admin PATCH with `gstin`/`pan`/`stockRules` fields; GET settings | GSTIN and PAN unchanged (not in the update schema, so ignored); FEFO and no-negative shown and unchanged (AC REQ-059 #1); `version` mismatch 409 `conflict-version` | BE-036 |
| BE-T-092 | MasterConfiguration (int.) | WhatsApp on without keys; save keys and reload; staff with every permission opens it | `active=false`, `inactiveReason=keys-needed`, message (AC WB-1.3.1 #1); only `last4` returned (#2); 403 (AC REQ-060 #3) | BE-037 |
| BE-T-093 | Subscription view (int.) | 5-staff plan with 3 staff users (2 active, 1 invited) and 1 deactivated; renewal | `staff 3 of 5` (invited and active count, as the limit), renewal date = end + 1 (AC REQ-059 #2, OQ-37); staff user 403 | BE-038 |
| BE-T-094 | Categories (int.) | list with global Food + own; update/delete the global one as Company Admin | both listed with `global=true` on Food; 422 `global-category-read-only` both times (AC WB-1.3.2 #1) | BE-039 |
| BE-T-095 | Brands (int.) | duplicate brand name (case-insensitive) in one company / in two companies; delete | 409 `brand-name-taken` / allowed; deleted and audited | BE-040 |
| BE-T-096 | UnitConverter (unit) | 1 box = 12 pcs, convert 2 boxes; pcs → box; box → kg | 24 pcs (AC WB-1.3.1 #3); 0.1667 inverse at 4 decimals; `no-conversion` | BE-041 |
| BE-T-097 | Suppliers (int.) | supplier with valid / invalid-checksum GSTIN; state differs from GSTIN | state code derived from GSTIN / 400 `invalid-gstin` (AC REQ-020 supplier); 400 state mismatch | BE-042 |
| BE-T-098 | Tax master (int.) | new company reads tax systems, rates, HSN search; a second system row added in a test migration | IN-GST with OQ-31 rates, HSN found by code and words, INR (AC REQ-021 #1); GST rows and existing defaults unchanged (#2) | BE-043 |
| BE-T-099 | TaxCalculator (unit) | tax-inclusive 112 at 12% intra-state; exclusive 100 at 12% | taxable 100.00, CGST 6.00, SGST 6.00 (AC REQ-062 #2); same split from 100 exclusive | BE-044 |
| BE-T-100 | PlaceOfSupply (unit + int.) | seller 24, buyer 27; both 24; buyer without GSTIN in 27; 24 → 97 (other territory) | IGST (AC WB-1.3.3 #2); CGST+SGST; IGST from given state; IGST | BE-045 |
| BE-T-101 | Import (int.) | units file with one unknown `convertsTo` row; confirm twice with the same and with another key | that row `invalid` with `unknown-unit`, others `valid` (AC WB-1.3.3 #3); nothing imported twice (#4), 200 with the same job | BE-046, BE-048 |
| BE-T-102 | Export (int.) | export suppliers as xlsx and csv; cell "=1+1"; 50,001 rows; staff without `suppliers:export` | all suppliers with template columns (AC REQ-022 #3); `'=1+1`; 422 `export-too-large`; 403; `data-export` event | BE-047 |
| BE-T-103 | Import definitions (int.) | import each of categories, brands, units, suppliers incl. one existing natural key | rows created or updated by natural key, audited with the job id; master rules (duplicate GSTIN, global parent) applied | BE-048 |
| BE-T-104 | Journey (int.) | company set up from zero incl. imports (TS-020 WB-1.3.4 steps) | each step passes; cross-tenant suite over the new routes passes | BE-049 |
| BE-T-135 | CompanySettings (int.) | defaults on first read; save prefix, sizes, reminders, threshold, valuation; idle override 10 min then a request after 11 idle minutes | OQ-36 defaults; saved and audited; session ends 401 `session-expired` (REQ-006 AC) | BE-036 |
| BE-T-136 | Bank number (int.) | save bank account number; read settings; read `secret_values` row; save without the field | stored encrypted under `company:<id>` / `bank.accountNumber`; only `last4`; ciphertext only; previous value kept | BE-036 |
| BE-T-137 | FeatureState (unit) | each feature: off; on without keys; on with keys and fields; not in plan; managed elsewhere | inactive reasons `switched-off`, `keys-needed`, `fields-needed`, `not-in-plan`, `not-set` and `active` exactly per TS-012 table | BE-037 |
| BE-T-138 | Feature secrets (int.) | company A saves key, company B reads its configuration; key read by `IFeatureGate`; impersonated save; secret store not configured; key fails format check | B sees none; `secret-used` event without the value; `secret-saved` attributed to the Super Admin; 422 `secret-store-not-configured`; 400 and nothing stored | BE-037 |
| BE-T-139 | Units (int.) | create box/pcs; conversion to a non-base; second conversion for one unit; delete a used unit; convert endpoint | 422 `invalid-conversion`; 409 `conversion-exists`; 409 `unit-in-use`; 24 via the API | BE-041 |
| BE-T-140 | Categories (int.) | own sub-category under global Food; own name equal to a global name; third level; delete own with children; Super Admin deletes used global; compliance profiles as staff | created with `globalParentId`; 409 `category-name-taken`; 422 `invalid-parent`; 409 `category-in-use`; 422 `category-in-use`; list returned | BE-039 |
| BE-T-141 | Suppliers (int.) | duplicate name; duplicate GSTIN; no GSTIN; paging and `active` filter; tenant B reads A's supplier | 409 `supplier-name-taken`; 409 `supplier-gstin-taken`; created; filtered; 404 | BE-042 |
| BE-T-142 | TaxCalculator (unit) | inclusive and exclusive for each OQ-31 rate; paise rounding; IGST; exempt and nil types | totals add up to the paise; IGST equals the CGST+SGST sum; zero tax lines | BE-044 |
| BE-T-143 | TaxDefaults (int.) | first read; 12% split 6/6/12; split not matching the master; rate not in master; staff save; reopen | `not-set`; saved and audited (AC REQ-062 #1); 422 `invalid-tax-split`; 422 `rate-not-in-tax-master`; 403; same values (AC WB-1.3.2 #2) | BE-044 |
| BE-T-144 | TaxDefaultPolicy (unit) | default 6+6, product A on default, product B 2.5+2.5 own; default → 9+9 | only A selected (AC WB-1.3.3 #1, AC REQ-062 #4 at policy level; database run in WB-1.4.1/WB-1.4.4) | BE-066 |
| BE-T-145 | Rate changes (int.) | change default 12% → 18%; list history; update or delete a `tax_rate_changes` row as the app role | one row with old, new, who and when (AC REQ-062 #3); listed newest first; refused | BE-066 |
| BE-T-146 | Spreadsheet limits (unit) | file 5 MB + 1; 5,001 rows; zip bomb (ratio over 100:1); renamed binary; missing required column; formula cell; 1,001-character cell; csv with BOM; empty file | 413; 422 `import-too-many-rows`; 422 `file-unreadable`; 415; 422 `template-mismatch`; row error `formula-not-allowed`; row error; read; 422 `import-empty` | BE-046 |
| BE-T-147 | Import lifecycle (int.) | upload → validating → preview; fix a row; revalidate; confirm; worker restart mid-validation; tenant B reads A's job; staff without `<entity>:create` | statuses in order; row valid after fix; confirm skips invalid rows (OQ-32), a row made invalid by data changed since preview sends the job back with `rows-changed` and nothing imported; job resumes; 404; 403 | BE-046 |
| BE-T-148 | Offboarding coverage (int.) | company with rows in every new MS-1.3 table and a company secret; export then purge | each table in the export or on the excluded list; no secret or bank number exported; rows and company-scope secrets gone; other company untouched (extended each batch) | BE-036, BE-037, BE-049 |
| BE-T-149 | Import cleanup (int.) | jobs 29 and 31 days old; two runner instances | only the 31-day job and its rows removed; one run | BE-046 |
| BE-T-150 | Products (int.) | create with `taxOnDefault` (defaults 6/6/12); without defaults; duplicate SKU (case) and barcode; barcode `8901234567891` with a wrong check digit; global Food category; unit of company B; staff without `products:create`; stale `version`; `getProductDefaults` as staff | rates copied; 422 `tax-defaults-not-set`; 409 `sku-taken` / `barcode-taken`; 400 on `barcode`; created with profile food; 404; 403; 409 `conflict-version`; defaults returned | BE-050 |
| BE-T-151 | Compliance (unit + int.) | Food product without each FSSAI and Legal Metrology field; Packaged without `dimensions`; Other with none; unknown field code; category changed Food → Other | 400 per missing `compliance.<code>` (AC REQ-083 #1); saved; saved (AC REQ-083 #2); 400; saved, food values dropped | BE-050 |
| BE-T-152 | Product images (int.) | upload `product-image` 1.5 MB PNG; 3 MB PNG; 30-megapixel PNG; staff without products permissions; set 3 images then reorder; image of company B; a 9th image; image used by another product; `getFile size=thumb` | 201 with renditions 160/800; 413 with `maxBytes` (AC REQ-126 #1); 422 `image-too-large`; 403; `getProduct` lists them in order (AC REQ-126 #2); 404; 400; 409 `image-in-use`; WebP ≤ 160 px | BE-069 |
| BE-T-153 | Tax on products (int.) | default 6+6; A on default, B own 2.5+2.5; default → 9+9; apply default to B; apply with a company-B id; apply without defaults; exempt product selected | only A changes, `productsUpdated` 1, A's row 9/9/18 (AC WB-1.3.3 #1 on rows, REQ-062 #4); B on default with one `product`/`apply-default` rate change; 404 and nothing changed; 422; skipped | BE-068 |
| BE-T-154 | Product limit and usage (int.) | plan with 2 products: create 3rd; two parallel creates at 1 of 2; deactivate one, create; reactivate at 2 of 2; usage and subscription view | 422 `plan-limit-reached` (`limit=products`); exactly one succeeds; created; 422; product count = active products (REQ-007 AC 2 data) | BE-050 |
| BE-T-155 | Product import (int.) | file with full columns; update by SKU; `taxRate` empty / 18; unknown unit; category "Own > Child" and global "Food"; Food row missing `ingredients`; 3rd row over the plan limit; export with a name "=1+1" | created; updated, audited with the job; on default / own 9+9+18 with a rate change `import`; `unknown-unit`; both resolve; row invalid on `ingredients`; row invalid `plan-limit-reached`; `'=1+1`, template columns | BE-062 |
| BE-T-156 | Product list and delete (int.) | `q` by SKU prefix, barcode, name part; `fields=id,name,onHandQty`; `fields=passwordHash`; sort `-updatedAt`; delete a new product; delete one with a rate change; delete a brand and a unit in use | matches; only those fields; 400; ordered; 204 with its stock row gone; 422 `product-in-use`; 422 `brand-in-use` / `unit-in-use` | BE-050 |
| BE-T-157 | Approvals (int.) | staff reduce above the value; Company Admin reduce above the value; approve; same approve again with the same key; approve with another key; reject without note / with note; staff calls approve; 'login as' approve. Notifications (CHG-103): staff request seen by the active Company Admin of the company and not by the admin of another company; then the same company's single admin (one Company Admin per company, `ux_users_company_admin`) set to invited, then deactivated, between requests (corrected 2026-12-07, review of CHG-105); approve; reject with note; approve after stock fell (`insufficient-stock`) and after the lot's supplier was deactivated (`approval-failed`); the replay and the 409 above; an approve rolled back by `stock-busy`; requester email preference default and switched on | 202 pending, stock unchanged, `approval-requested` once to each of the three (link `/approvals`; item, quantity, direction, value, requester), none to the deactivated or other-company admin; Company Admin's own 201: no notification; 201 applied; applied, requester gets `approval-decided` (outcome approved, link `/stock/adjustments?status=applied`); replay of the first 200 and the 409 add no second row (one row per key `approval:{id}:requested` / `approval:{id}:decided` and user); 400 / rejected with the note in the requester's notification; failed: requester notified with the reason, rows committed; rolled-back approve: no notification row and no email; email: admins by default, requester only after switching it on; `getNotificationPreferences` without rows lists both new types (`approval-requested` on, `approval-decided` off); 403; audited with the Super Admin and impersonation flag | BE-054 |
| BE-T-158 | Posting idempotency (int.) | posting that fails after the movement insert (fault injected); retry after 61 s with an `in_progress` record of the same hash (fake clock); postOpeningStock without the key | nothing posted and no completed record; the retry runs once; 400 | BE-052 |
| BE-T-159 | Engine rules (unit + int. + architecture) | quantity 1.5 pcs (decimals 0); opening after an adjustment; batch expiry before manufacturing; batch selling 105 with MRP 100; holding number reused; unit change of a stocked product; quantity setter called outside `StockPosting` | 400; 422 `opening-stock-closed`; 400; 422 `price-above-mrp`; 409 `holding-number-taken`; 422 `unit-locked`; architecture test fails | BE-051, BE-052 |
| BE-T-160 | Stock masters (int.) | raw material duplicate code (case); packing duplicate name; label for product, size, language twice; label design PDF 4 MB / EXE renamed .pdf / PNG 3 MB; masters of company B by id; create makes a stock row | 409 `code-taken`; 409 `name-taken`; 409 `label-exists`; 201 / 415 / 413; 404; row with holding kind lot | BE-056, BE-057, BE-058 |
| BE-T-161 | Wastage (int.) | misprint on a raw material; staff spoilage above the approval value; Company Admin approves it; list by reason and type; spoilage beyond stock | 400; 202 pending; posted with source `wastage`; listed with value and user; 422 `insufficient-stock` | BE-058 |
| BE-T-162 | Alert job details (int., fake clock) | restock above the minimum then fall again; batch at 40, 20, 12 and −1 days over four runs; job twice a day; acknowledge; company B's items; notification dedupe | resolved then a new alert; alerts 30, 15, 0 once each (no late 30 at 12 days); nothing new; acknowledged, still open; only B's alerts in B; one notification per admin per day | BE-059 |
| BE-T-163 | Barcodes (int.) | product with valid EAN-13; with text barcode; without barcode; `symbology=ean13` on text; QR svg; 30 labels on `a4-24`; 501 for one product; 1,001 in all; product of company B | EAN-13 PNG; Code 128; Code 128 of the SKU; 422 `barcode-not-encodable`; SVG; PDF of 2 pages and 30 labels (PdfPig); 400; 400; 404 | BE-061 |
| BE-T-164 | Valuation and expiry (int.) | raw material 10 kg at 50; finished batch without selling price; expiry view within 30 days with an expired lot; thresholds with 2 decimals on a pcs item | cost 500, selling null (OQ-T9); product selling price used; listed by expiry, expired included; 400 | BE-060 |
| BE-T-165 | PH-1 gate (int., fake clock) | 31 uploads in a minute by one user; unreferenced file 25 h old, referenced one, unreferenced 1 h old | 31st 429 with `Retry-After`; only the 25 h file and its storage removed | BE-070 |
| BE-T-105 | Product validation (unit + int.) | MRP 100 selling 105; HSN 3 digits; Food product without FSSAI fields; Other category | refused; refused; refused; no compliance required (AC WB-1.4.1, REQ-083) | BE-050 |
| BE-T-106 | Stock schema (int.) | direct SQL sets `qty_on_hand = -1`; UPDATE on `stock_movements` | CHECK violation; trigger exception | BE-051 |
| BE-T-107 | FefoAllocator (unit) | batches 10 Jan and 20 Jan, allocate 5; null expiry; ties; pinned batch; shortfall | 10 Jan first (AC WB-1.4.2 #1); nulls last; by received_at; pinned only; `Shortfall(available)` | BE-052 |
| BE-T-108 | StockPostingService (int., concurrency) | 3 on hand, two parallel 2-unit reductions via barrier, 25 iterations | exactly one success, one 422 `insufficient-stock`; final 1; ledger sum 1 (AC WB-1.4.2 #2) | BE-052 |
| BE-T-109 | StockPostingService (int.) | two multi-item postings in opposite item order, in parallel | both complete, no deadlock | BE-052 |
| BE-T-110 | Ledger property (int.) | seeded random 200 postings over 3 items | after each: item on hand = Σ deltas, holding qty = Σ its deltas, none negative (AC REQ-024 #2) | BE-052 |
| BE-T-111 | StockPostingService (int.) | issue 4 with 3 on hand; lock held > 5 s by another transaction | 422 naming item and available 3 (AC REQ-025 #2); 409 `stock-busy` | BE-052 |
| BE-T-112 | Opening stock (int.) | opening 50; same request twice with one key | ledger opening +50, on hand 50 (AC REQ-024 #1); one lot only; lot fields stored (AC REQ-032 #1) | BE-053 |
| BE-T-113 | Adjustments (int.) | above approval value; without reason; approve after stock fell | stock changes only after approval (AC WB-1.4.2 #3); 400 (AC REQ-026 #2); request `failed` | BE-054 |
| BE-T-114 | Stock queries (int.) | two batches of one product | quantity and price per batch in FEFO order (AC REQ-032 #2); preview matches allocator | BE-055 |
| BE-T-115 | Price history (int.) | stock-in lots at 50 (10 kg) and 60 (30 kg) | latest 60, average 57.50 (AC WB-1.4.3 #1, see C-4) | BE-056 |
| BE-T-116 | Packing (int.) | stock-in, adjust, ledger of a packing item | movements and on hand consistent | BE-057 |
| BE-T-117 | Labels wastage (int.) | 20 labels misprinted; 5 kg spoilage of raw material | label stock −20, listed in wastage (AC WB-1.4.3 #2); RM −5 kg, wastage movement (AC REQ-031 #2) | BE-058 |
| BE-T-118 | Alert job (int., fake clock) | min 10, stock 9, job runs twice; batch expiring in 15 days; packing item below min | one low-stock alert (AC WB-1.4.3 #3); one 15-day alert (AC REQ-027 #2); alert (AC REQ-037 #2) | BE-059 |
| BE-T-119 | Valuation (int.) | 10 units cost 50, selling 80 | 500 at cost, 800 at selling (AC REQ-028) | BE-060 |
| BE-T-120 | Barcode labels (int.) | print 10 labels for a product | PDF with 10 labels (AC REQ-029) | BE-061 |
| BE-T-121 | Product import (int.) | row without HSN | marked invalid (AC WB-1.4.1 #4) | BE-062 |
| BE-T-122 | Journey (int.) | product → opening stock → adjustment with approval → valuation → alerts; Products view-only role | all steps pass; REQ-001 AC 1 on Products (C-1) | BE-063 |
| BE-T-123 | Database roles (int., as the application user) | create table; update and delete an audit row; normal reads and writes | refused by the database; refused; work (AC WB-1.2.1 #3) | BE-064 |
| BE-T-124 | Startup guard (int.) | start with the owner connection; with the application connection | refuses to start with a clear message; starts | BE-064 |
| BE-T-125 | Subscription (unit) | every action from every status; month-end and leap-year periods; pause and resume | allowed transitions only; end dates as TS-008 | BE-022 |
| BE-T-126 | Expiry job (int., fake clock) | run twice on one day; one company fails; renew after a manual and after a subscription suspension | no second event; others processed; only the subscription suspension lifted | BE-023 |
| BE-T-127 | Limits and modules (int.) | two parallel creates at 4 of 5; reactivate at 5 of 5; module not in plan; eCommerce off | exactly one succeeds; 422; 403; eCommerce modules absent (AC REQ-008 #2) | BE-024 |
| BE-T-128 | Notifications and metering (int.) | read own; read another user’s id; email off; meter flush | read; 404; no email (AC REQ-123 #2); counter equals requests | BE-025, BE-026 |
| BE-T-129 | Invoices (int.) | same state; other state; settings missing; same period twice; PDF | CGST+SGST; IGST; 422; 409; text holds number, GSTINs and amounts | BE-027 |
| BE-T-130 | Manual payment (int.) | pay; wrong amount; same key twice; after `renew`; suspended company | paid, extended, in history (AC WB-1.2.2 #4); 422; one payment; not extended twice; reactivated | BE-028 |
| BE-T-131 | Razorpay order (int., fake gateway) | own invoice; another company’s; paid; repeat; gateway timeout | server amount; 404; 422; order reused; 502 and nothing paid | BE-065 |
| BE-T-132 | Webhook hardening (int.) | amount mismatch; unknown order; second capture; failed event; log output | ignored and logged; ignored; `excess`; `failed`; no body or secret logged | BE-065 |
| BE-T-133 | Offboarding data (int.) | export content; formula cell; purge; other company | no hashes or secrets; neutralised; tenant rows and files gone, invoices kept; untouched | BE-034 |
| BE-T-134 | Audit labels (int.) | entry with company, admin role and photo ids; foreign id | names returned; no label | BE-067 |
| BE-T-166 | PurchaseOrderRules (unit, WB-2.1.1) | every action (edit, submit, approve, reject, cancel, receive) from every status and approval state | allowed transitions only (TS-025 step 2); cancel refused once anything is received; edit refused while pending | BE-072 |
| BE-T-167 | DocumentTotals (unit, WB-2.1.1) | intra-state 18 % line 3 × 33.3333; inter-state same; 0 % line; paise rounding over 100 lines | CGST = SGST = 9 % each, IGST 0; IGST 18 %; zero tax; grand total = Σ rounded lines | BE-071 |
| BE-T-168 | PO approval (int., WB-2.1.1) | value 50,000: staff submits 60,000; staff submits 50,000; Company Admin submits 60,000; approve; approve again; reject with note then edit and resubmit; staff calls approve; `poApprovalValue` empty → `approvalValue`; notifications | 202 draft, approval pending, one request, `approval-requested` to the Company Admin (AC WB-2.1.1 #1); 200 approved (AC #2); 200 approved, no request; approved, requester gets `approval-decided`; 409 `approval-already-decided`; draft with note, editable; 403; threshold 5,000 used; `listApprovals` shows no PO row | BE-072 |
| BE-T-169 | PO commands (int., WB-2.1.1) | create twice with one key; expected before order date; inactive supplier; duplicate item; rate not in the tax master; edit while pending; stale `version`; cancel draft; cancel approved | one PO (AC #4); 400; 422 `supplier-inactive`; 400 `duplicate-item`; 422 `rate-not-in-tax-master`; 422 `po-not-editable`; 409; cancelled; cancelled | BE-072 |
| BE-T-170 | Draft from alert (int., WB-2.1.1) | open low-stock alert on a raw material with default supplier, reorder 25; click twice; packing item without default supplier, no body; same with `supplierId`; resolved alert; another company's alert | draft PO with item, supplier, quantity 25 and the latest price (AC #3); second call 200 with the same PO; 422 `supplier-required`; 201; 422 `alert-not-open`; 404 | BE-073 |
| BE-T-171 | PO tenancy and permissions (int., WB-2.1.1) | company B user gets, edits, submits, approves company A's PO; A's PO with B's supplier or item; staff without `purchase_orders:create` | 404 each (AC #5); 404; 403 | BE-072 |
| BE-T-172 | Document numbers (int., WB-2.1.1) | 20 parallel PO creates; first create in a new financial year; create rolled back | numbers 1–20 without duplicates; `PO/2728/00001`; number not used, next create takes it | BE-071 |
| BE-T-173 | ReceiptRules (unit, WB-2.1.2) | ordered 100: receive 60, then 40, then 1; two lines on one PO line summing over open | open 40 and partly received; closed; refused; refused | BE-074 |
| BE-T-174 | GRN partial and full (int., WB-2.1.2) | PO 100 units, GRN 60; GRN 40; GRN on a draft PO; GRN 101 on a fresh PO | PO partly received, 40 open (AC WB-2.1.2 #1); closed; 422 `po-not-receivable`; 422 `receipt-exceeds-open-quantity` with `open` 100 | BE-074 |
| BE-T-175 | GRN stock (int., WB-2.1.2) | finished goods line with expiry and MRP; raw material line; finished goods without expiry; batch number taken | batch created with supplier and PO rate (AC #2); lot exists, ledger shows a `purchase` movement, on hand up (AC #3); 400; 409 `holding-number-taken`, nothing saved | BE-074 |
| BE-T-176 | GRN idempotency (int., WB-2.1.2) | same create twice with one key; fault after the posting; same key different body | one GRN, one movement (AC #4); nothing saved, no completed key; 422 `idempotency-key-reused` | BE-074 |
| BE-T-177 | GRN concurrency (int., WB-2.1.2) | open 10, two parallel GRNs of 10 released by a barrier, 25 iterations | exactly one 201 and one 422; received 10; lot quantity 10; ledger sum 10 (AC #5) | BE-074 |
| BE-T-178 | GRN photos and tenancy (int., WB-2.1.2) | upload `delivery-photo` PNG 1.5 MB; 3 MB; staff without `goods_receipts:create`; add 11th photo; photo used by another GRN; company B reads A's GRN or adds a photo | 201 with renditions; 413; 403; 422 `too-many-photos`; 422 `image-in-use`; 404 | BE-075 |
| BE-T-179 | Purchase tax (unit, WB-2.1.3) | supplier same state 5 %; other state 18 %; discount 10 on 3 × 33.3333 and on 3 × 33.33; freight 100 at 18 %; round-off 0.40; discount above quantity × rate | CGST 2.5 + SGST 2.5; IGST 18; taxable 90.00 and 89.99, rounded per line; freight taxed; totals add up to the paise; 400 | BE-076 |
| BE-T-180 | Direct bill (int., WB-2.1.3) | bill for 100 kg raw material at 52 without a GRN; finished goods line without expiry | new lot of 100 kg at 52.0000, ledger `purchase` movement, price history row `purchase` 52 (AC WB-2.1.3 #1); 400 | BE-076 |
| BE-T-181 | Bill on a GRN (int., WB-2.1.3) | GRN 100 at PO rate 50; 30 consumed by an adjustment; bill 100 at 55; then a second GRN of 40 billed 20 at 60 | stock unchanged, billed 100 on GRN and PO lines (AC #2); lot cost 55, earlier movements keep 50, valuation 70 × 55, price history 55 (D-1 (4)); lot cost (20 × 60 + 20 × PO rate) ÷ 40; over-billing 1 more → 422 `bill-exceeds-received` | BE-076 |
| BE-T-182 | IGST on bills (int., WB-2.1.3) | company state 24, supplier 27, line 18 % | IGST 18 % captured per line as input tax, CGST/SGST 0, supply `inter-state` (AC #3) | BE-076 |
| BE-T-183 | Stored rates (int., WB-2.1.3) | bill a product at 12 %; change the product to 18 %; read and PDF the bill | bill keeps 12 % and its amounts (AC #4) | BE-076 |
| BE-T-184 | Bill uniqueness and idempotency (int., WB-2.1.3) | same supplier bill number twice (different case); same number for another supplier; two parallel creates with one number; same create twice with one key | 409 `bill-number-taken` (AC #5); 201; one 201 and one 409; one bill | BE-076 |
| BE-T-185 | Bill reads and files (int., WB-2.1.3) | prefill from a half-billed GRN; attach PDF 4 MB, EXE renamed .pdf, PNG 3 MB; list filters open/paid; company B reads A's bill, GRN draft or attaches; staff without `purchase_bills:create` | unbilled lines with PO rate; 200 / 415 / 413; filtered; 404; 403 | BE-077 |
| BE-T-186 | SupplierBalance and PayableAgeing (unit, WB-2.1.4) | bill 10,000 paid 4,000; debit note 2,000 on a paid bill; bills due −5, 10, 45, 75, 120 days; advance 1,000 unallocated | outstanding 6,000; credit 2,000; one amount per bucket (not due, 1–30, 31–60, 61–90, over 90); net = buckets − 1,000 | BE-079, BE-080 |
| BE-T-187 | Partial payment (int., WB-2.1.4) | bill 10,000; payment 4,000 allocated to it; supplier ledger | 6,000 outstanding on the bill and the ledger closing balance (AC WB-2.1.4 #1) | BE-079 |
| BE-T-188 | Debit note (int., WB-2.1.4) | return 5 units of a GRN-billed lot, intra-state 12 %; return 5 more than billed; direct-bill batch return | stock −5 from that lot, `return` movement, tax reversed at 6 + 6 %, supplier balance reduced by value + tax (AC #2); 422 `return-exceeds-billed`; batch −5 | BE-078 |
| BE-T-189 | Return limits and concurrency (int., WB-2.1.4) | lot has 3 left (rest used), return 5; two parallel returns of 3 from a lot of 3, 25 iterations | 422 `insufficient-stock`, no debit note, stock, balance and tax unchanged (AC #3); exactly one succeeds, lot 0, never negative | BE-078 |
| BE-T-190 | Advance (int., WB-2.1.4) | advance 5,000 with no allocation; later bill 3,000 settled from it; allocate 3,000 more | payment unallocated 2,000, bill outstanding 0, supplier balance −2,000 (credit) (AC #4); 422 `allocation-exceeds-outstanding` | BE-079 |
| BE-T-191 | Allocation rules (int., WB-2.1.4) | allocations above the payment; to another supplier's bill; two parallel payments allocating the last 1,000 of one bill; same payment twice with one key; mode `bitcoin` | 422 `allocation-exceeds-payment`; 422 `allocation-supplier-mismatch`; one succeeds, one 422; one payment; 400 | BE-079 |
| BE-T-192 | Bill PDF (int., WB-2.1.4) | PDF of an intra-state bill with freight and round-off; of an inter-state bill | text (PdfPig) holds numbers, supplier GSTIN, CGST/SGST or IGST per line, totals and amount in words; `Content-Disposition` attachment `PB-2627-00001.pdf` | BE-080 |
| BE-T-193 | Ledger and ageing reads (int., WB-2.1.4) | ledger range with an earlier bill; range 367 days; ageing as of a fixed date (fake clock); company B reads A's supplier ledger; staff without `supplier_payments:view` | opening balance includes it, running balance right; 400; buckets as BE-T-186; 404; 403 | BE-080 |
| BE-T-194 | Purchasing journey (int., WB-2.1.5) | TS-029 steps end to end; company B lists every purchasing route | every step passes; on hand = Σ ledger per item; supplier balance = bills − payments − debit notes; ageing net = outstanding − unallocated (AC WB-2.1.5 #1, #2); B sees none of A's records (AC #3, with BE-T-073) | BE-081 |
| BE-T-195 | Sales rules (unit, WB-2.2.1) | `SalesTotals`: exclusive 3 × 33.33 at 18 % intra-state; inclusive 112 at 12 %; discount 10.50; nil-rated line; charges 50 at 18 %; totals 1,234.49 and 1,234.50 (round-off); `MrpRule` exclusive 100 + 18 % vs MRP 118 and 117.99; `SalesPlaceOfSupply` each source in order; `InvoiceTypeRule` with and without GSTIN; `FefoAllocator` with `sellableOn` (expired yesterday, expiring today) | CGST = SGST 9 %; taxable 100, tax 12; discount before tax; 0 tax with type; charge taxed; round-off −0.49 and +0.50; allowed / `price-above-mrp`; chosen > ship-to > gstin > billing > company; b2b suggested / b2c; expired dropped, today kept; 100 % branch coverage | BE-082 |
| BE-T-196 | Invoice FEFO and stock (int., WB-2.2.1) | product with batches expiring 10 Jan and 20 Jan (fake clock 1 Jan), bill 5; bill 15 with 10 + 8 on hand; pin the 20 Jan batch; batch expired 31 Dec first by FEFO; pin it | 10 Jan batch used, `sale` movement, on hand −5 (AC WB-2.2.1 #1); two stored lines (10 + 5) with own prices; 20 Jan used; expired skipped (AC #2); 422 `batch-expired` | BE-084 |
| BE-T-197 | No negative stock (int., WB-2.2.1) | 2 on hand, bill 3; 3 on hand, two parallel invoices of 2 released by a barrier, 25 iterations; second line short in a two-line bill | 422 `insufficient-stock` with available 2, requested 3, `lineIndex` 0, nothing saved, no number used (AC #3); exactly one 201 and one 422, on hand 1, ledger sum right (AC #10); nothing posted for either line | BE-084 |
| BE-T-198 | Tax and place of supply (int., WB-2.2.1) | company 24, customer GSTIN 27; customer state 24; walk-in; ship-to 29 for a 24 customer; chosen 27; product at 12 % billed, then product changed to 18 % and invoice read | IGST (AC #4); CGST + SGST; intra-state from company state; IGST with ship-to source; IGST chosen; invoice keeps 12 % and its amounts (AC #8) | BE-084 |
| BE-T-199 | B2B/B2C (int., WB-2.2.1) | preview with buyer GSTIN; create without `invoiceType`; create b2c with GSTIN; create b2b without GSTIN; walk-in b2b | suggested b2b; saved b2b; saved b2c and kept on read (AC #5); 422 `b2b-needs-gstin`; 422 `b2b-needs-gstin` | BE-084 |
| BE-T-200 | Numbering (int., WB-2.2.1) | 20 parallel creates; last invoice of 31 Mar then 1 Apr (fake clock); prefix changed INV → SHOP mid-year; settings prefix `ABCDEF`; create rolled back by a stock shortfall; invoice dated before the last one; 6-digit overflow with a 5-character prefix (sequence row seeded at 99,999) | `INV/2627/00001`…`00020` unique and consecutive; `INV/2728/00001` (AC #6); `SHOP/2627/00021`; 400 on settings (AC #7); next create takes the number; 422 `invoice-date-before-last`; `INV/2627/100000` fits, `ABCDE/2627/100000` → 422 `invoice-number-too-long` | BE-082, BE-084 |
| BE-T-201 | Idempotency and device time (int., WB-2.2.1) | same create twice with one key; same key different body; fault after the posting; `deviceCreatedAt` 10 minutes earlier | one invoice, one movement set (AC #9); 422 `idempotency-key-reused`; nothing saved, no completed key; stored as device time, `createdAt` = server clock | BE-084 |
| BE-T-202 | Customers and walk-in rules (int., WB-2.2.1) | create with valid GSTIN 27 and no state; invalid checksum; GSTIN 27 with state 24; credit bill walk-in; cash bill walk-in without name; inactive customer billed; sellable products for a sales role without `stock:view`, `q` = barcode | state 27; 400; 400; 422 `customer-required`; buyer "Cash customer", b2c; 422 `customer-inactive`; 200 with the FEFO-first non-expired batch | BE-083, BE-084 |
| BE-T-203 | Cancel, reads, tenancy, permissions (int., WB-2.2.1) | cancel today; cancel tomorrow (fake clock); cancel twice; list filters billType, invoiceType, status, customer, date; company B gets, cancels, previews with A's product or batch, bills A's customer; staff without `sales_invoices:create` / `:edit` | cancelled, `return` movements to the same batches, number kept; 422 `invoice-not-cancellable`; second is 422; filtered; 404 each (AC #11); 403 | BE-085 |
| BE-T-204 | AmountInWords and model (unit, WB-2.2.2) | 1,23,45,678.50; 100000; 0.99; rate-wise summary of lines at 5 %, 12 %, 12 % and a nil-rated line | "Rupees One Crore Twenty Three Lakh Forty Five Thousand Six Hundred Seventy Eight and Fifty Paise Only"; "Rupees One Lakh Only"; "Rupees Zero and Ninety Nine Paise Only"; two rate rows plus "Nil-rated" | BE-086 |
| BE-T-205 | Invoice PDF A4 (int., WB-2.2.2) | intra-state B2B with charges and round-off; inter-state B2B; walk-in B2C; cancelled | text (PdfPig) holds "Tax Invoice", number, both GSTINs, HSN per line, batch and expiry, place of supply with state name and code, B2B/B2C, CGST/SGST or IGST, rate-wise totals, round-off, amount in words (AC WB-2.2.2 #1); "Cancelled" (AC #5); `Content-Disposition` `INV-2627-00001.pdf` | BE-086 |
| BE-T-206 | Thermal PDF (int., WB-2.2.2) | same invoice with `format=thermal`; 40 lines; item name of 200 characters | page width 80 mm (226.8 pt ± 1); the mandatory fields of BE-T-205 present (AC #1); page height grows, no text cut | BE-086 |
| BE-T-207 | Branding, QR, bank (int., WB-2.2.2) | settings with terms, `upiId` `shop@okbank`, bank set; invalid `upiId`; no UPI ID; cancelled invoice; `printBankOnInvoice` false | logo, terms and full account number printed, one `secret-used` event purpose `invoice-pdf`; QR decodes (ZXing) to `upi://pay?pa=shop%40okbank…&am=<due>&cu=INR&tn=INV%2F2627%2F00001` (AC #4); 400; no QR; no QR; no bank block, no secret read | BE-086 |
| BE-T-208 | Share link and shared PDF (int., WB-2.2.2) | create link channel whatsapp for a buyer mobile; anonymous GET with the token; after 31 days (fake clock); after revoke; random token; 31 requests in a minute from one IP; company suspended; company B creates a link for A's invoice; database row | 201 with `url`, `message`, `whatsappUrl` `https://wa.me/91…?text=…` and `smsUri`; 200 inline PDF, no-store, noindex, open count 1 (AC WB-2.2.2 #2); 404 `share-link-invalid` (AC #3); 404; 404 same body and status; 429; 404; 404; only the SHA-256 hash stored, token absent from logs | BE-087 |
| BE-T-209 | Email and permissions (int., WB-2.2.2) | email with a fake `IEmailSender` to the buyer's address; customer without email and no `to`; sender throws; 201st email of the day; staff without `sales_invoices:create`; replay with the key | one message with subject "Invoice INV/2627/00001 from <company>", the link, company name as sender name, reply-to company email, no attachment (AC #2); 400; 202 `sent=false`, link works; 429 `email-limit-reached`; 403; one link, one email | BE-087 |
| BE-T-210 | CustomerBalance and ReceivableAgeing (unit, WB-2.2.3) | invoice 5,000 paid 2,000; credit note 1,000 on a paid invoice; invoices 10 and 45 days past due and one not due; advance 1,000 | outstanding 3,000; credit 1,000; buckets 1–30, 31–60, not due; net = buckets − 1,000 | BE-088, BE-089 |
| BE-T-211 | Partial UPI payment (int., WB-2.2.3) | credit invoice 5,000; receipt 2,000 mode upi allocated to it; customer ledger | outstanding 3,000 on the invoice and as closing balance, receipt row with mode upi (AC WB-2.2.3 #1) | BE-088 |
| BE-T-212 | Cash bill receipt (int., WB-2.2.3) | cash bill walk-in with `payment.mode` card; cash bill without `payment`; credit bill with `payment`; credit bill for a customer with 15 days terms | receipt `RCT/2627/…` for the grand total, mode card, outstanding 0 (AC #3); mode cash; 400 `payment-not-allowed`; due date = invoice date + 15 | BE-088 |
| BE-T-213 | Allocation rules (int., WB-2.2.3) | advance 3,000, then settle a 2,000 invoice; allocate 2,000 more; another customer's invoice; cancelled invoice; two parallel receipts for the last 1,000; same receipt twice with one key; cancel an invoice that has a receipt | invoice paid, 1,000 advance left (AC #4); 422 `allocation-exceeds-outstanding`; 422 `allocation-customer-mismatch`; 422 `invoice-cancelled`; one succeeds, one 422; one receipt; 422 `invoice-not-cancellable` | BE-088 |
| BE-T-214 | Ledger and ageing reads (int., WB-2.2.3) | invoices 10 and 45 days overdue (fake clock); ledger range with an earlier invoice and a cancelled one; range 367 days; company B reads A's ledger; staff without `customer_receipts:view` | buckets 1–30 and 31–60 (AC #2); opening balance includes it, cancelled row 0, running balance right; 400; 404; 403 | BE-089 |
| BE-T-215 | Turnover (int., WB-2.2.3) | FY 2627: B2B 10,000 + B2C 5,000 taxable, one cancelled 2,000, credit note 1,000 B2C; invoice of FY 2526 | net b2b 10,000, b2c 4,000, total 14,000 without GST; months right; older year excluded | BE-089 |
| BE-T-216 | Offline sync (int., WB-2.2.3) | three items, the second short of stock; the same upload again; accepted invoice read; device time 6 minutes in the future; 8 days old; dated before the last online invoice; batch expired since; `kind` `stock-scan`; 51 items | accepted, conflict `insufficient-stock`, accepted with consecutive final numbers (AC #5); same results, one invoice each (AC #6); `createdAt` and `deviceCreatedAt` both shown, `source` sync (AC #7); rejected `device-time-out-of-range`; rejected; accepted with the device date; conflict `batch-expired`; 400; 400 | BE-090 |
| BE-T-217 | Sync races and access (int., WB-2.2.3) | two uploads with the same `clientId` at once (barrier, 25 iterations); staff without `sales_invoices:create`; company B replays A's `clientId` | one invoice, both get the same accepted result; 403; a new B invoice (clientId is per company), A's untouched | BE-090 |
| BE-T-218 | CreditNoteReversal and ChallanRules (unit, WB-2.2.4) | line taxable 100.00 for 3, returns 1, 1, 1; line with discount; challan sent 10, invoiced 6, return 5 | 33.33, 33.33, 33.34 (sum exact); reversal from the stored taxable; refused, open 4 | BE-091, BE-092 |
| BE-T-219 | Credit note (int., WB-2.2.4) | B2B invoice, return 2 of a batch; restock false; return above sold − returned; on a paid invoice; on a cancelled invoice; ledger after | credit note b2b, stock +2 to the same batch, `return` movement, tax at the invoice rates (AC WB-2.2.4 #1); no movement; 422 `return-exceeds-sold` (AC #3); customer credit; 422 `invoice-cancelled`; balance reduced | BE-091 |
| BE-T-220 | Credit note races and PDF (int., WB-2.2.4) | two parallel returns of the last 3 of a line (25 iterations); same create twice with one key; PDF | exactly one succeeds, `returned_qty` = quantity; one note; text holds "Credit Note", against-invoice number, B2B/B2C, tax | BE-091 |
| BE-T-221 | Challan issue (int., WB-2.2.4) | on-approval challan of 10 from FEFO batches; 10 more than on hand; expired batch; challan without customer and consignee | on hand −10, `issue` movement `delivery-challan`, no invoice (AC #4); 422 `insufficient-stock`; skipped / 422 when pinned; 400 | BE-092 |
| BE-T-222 | Invoice from challan and returns (int., WB-2.2.4) | invoice 6 of 10 from the challan; 5 more; return 4; challan PDF; two parallel invoices for the last 4 of a line | invoice covers 6, stock unchanged by the invoice, batches of the challan (AC #5); 422 `challan-quantity-exceeded`; stock +4 to the same batches, challan closed (AC #6); "Delivery Challan", "Not a tax invoice"; one succeeds | BE-092 |
| BE-T-223 | Tax summary (int., WB-2.2.4) | a month with 2 B2B invoices, 3 B2C invoices, 1 B2C credit note and 1 cancelled; range 367 days | b2b and b2c rows with invoices, credit notes and net separately (AC #2), cancelled counted apart; 400 | BE-093 |
| BE-T-224 | HSN hook (unit + int., WB-2.2.4) | `HsnDigitsPolicy` 4 digits required/not required, 6 digits required; invoice of a 4-digit-HSN product with the default `IHsnRequirement`; with a test double returning true | refused / allowed / allowed; 201; 422 `hsn-six-digits-required` | BE-093 |
| BE-T-225 | Sales journey (int., WB-2.2.5) | TS-034 steps end to end; company B lists every sales route and opens A's share token route only with its own tokens | every step passes; on hand = Σ ledger per item; customer balance = invoices − receipts − credit notes; ageing net = outstanding − unallocated; turnover = invoice taxable − credit-note taxable; numbers consecutive (AC WB-2.2.5 #1, #2); B sees none of A's records (AC #3, with BE-T-073) | BE-094 |

Coverage target: 80% lines on `Kalgee.Domain` and `Kalgee.Application`; 100% branch coverage on `Gstin`, `FefoAllocator`, `PermissionSet` and `TaxCalculator`; from MS-1.4 also `ComplianceRules`, `ExpiryThresholds`, `PriceSummary` and `Barcode`; from MS-2.1 also `PurchaseOrderRules`, `ReceiptRules`, `BillCostRule`, `DocumentTotals`, `SupplierBalance` and `PayableAgeing`; from MS-2.2 also `SalesTotals`, `SalesPlaceOfSupply`, `InvoiceTypeRule`, `MrpRule`, `SalesInvoiceRules`, `ShareMessage`, `CustomerBalance`, `ReceivableAgeing`, `DeviceTimeRule`, `CreditNoteReversal`, `ChallanRules` and `HsnDigitsPolicy`.

Manual check (developer, never reported as passed by automation):
- BE-M-001 (WB-1.2.3) With Razorpay test keys saved in platform settings and the API reachable through a public tunnel: pay an invoice in Checkout, confirm the webhook arrives, the invoice shows Paid and the subscription end date moves.
