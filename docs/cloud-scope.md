# Cloud Scope of Work — ERPKalagee

> Infrastructure to provision. Provider and IaC tool come from `SystemDesign.md` header
> (`cloud`, `iac`). Terraform structure keeps this provider-agnostic. Owned by `cloud-scope` skill.

**Not applicable until the hosting provider is decided (SD-010, needed before MS-5.3).** The header has `cloud: none` and `iac: none`; no `CL` items, sizing or cost estimates are written for PH-1. `terraform apply` will always be run by the developer (gate G3), never by an agent.

Local-development infrastructure for PH-1 (docker-compose dev database with PostgreSQL 17, Mailpit mail catcher, `.env.example`, CI workflow) is part of the backend scope: see `backend-scope.md` BE-006.

Inputs already known for the future cloud scope (from PH-1 design): PostgreSQL 15 or later (partial unique indexes with `NULLS NOT DISTINCT`, TS-017), a secret store for the JWT signing key, the secret-encryption master key, SMTP and Razorpay keys (SEC-001), file storage outside the web root (TS-003), the admin app and API on the same site for SameSite=Strict cookies (TS-002), FCM/APNs credentials per environment (SD-009, PH-5/PH-6).

## 1. Scope items
Not applicable yet (SD-010).

## 2. Terraform structure
Not applicable yet (SD-010).

## 3. Network, identity and secrets
Not applicable yet (SD-010).

## 4. Cost and sizing per environment
Not applicable yet (SD-010; cost ceiling is open question OQ-2 in SystemDesign).

## 5. Review guidelines
Not applicable yet. Security items: see `security.md` section "Cloud".

## 6. Validation scenarios
Not applicable yet. Apply is performed by the user only.
