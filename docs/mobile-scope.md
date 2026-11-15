# Mobile Scope of Work — ERPKalagee

> What the mobile builder must deliver. Framework (`mobile`) and platforms (`mobile_platforms`) come
> from the `SystemDesign.md` header. Owned by the `mobile-scope` skill. Delete this file's content and
> write "Not applicable" if the project has no mobile app.

**Not applicable for PH-1; the ERP Mobile App is PH-6** (header `mobile: flutter`, `mobile_platforms: [android, ios]`, SD-005, SD-011, SD-111, SD-112). No `MOB`, `MOB-REV`, `MOB-T` or `MOB-M` items exist yet; they are written at the start of PH-6 against the then-current contract.

## PH-1 API commitments the app depends on (in `api-contract.yaml` now, TS-001 / TS-002 / TS-007)
- `/v1` versioned routes; no breaking change inside `v1` (oasdiff check from WB-1.1.5, BE-T-075, BE-REV-009).
- `login` with `clientType: mobile` and `device` (name, platform android|ios, appVersion, pushToken, pushProvider); refresh token returned in the body for mobile (kept in Keystore/Keychain storage), rotation with reuse detection (`refreshToken`).
- Device sessions: `listSessions`, `revokeSession`, `logout`, `logoutAll`; logout removes the device's push token.
- Push token per device: `registerPushToken`, `removePushToken` (delivery is PH-5, REQ-124).
- Server-side inactivity timeout (`idleTimeoutMinutes` in the token response; same 30-minute default as the web, REQ-NFR-012).
- Bounded paging on every list (`page`, `pageSize` ≤ 100, `PageMeta`), `fields=` on product and stock lists (MS-1.4).
- `Idempotency-Key` on creates (required on stock postings, approvals and payments) so retried or offline-synced requests never duplicate.
- RFC 7807 problem details with stable `code` values; `version` for optimistic concurrency on edits.
- Server-stamped times; `device_created_at` stored where an operation accepts it (stock postings).
- Permissions from `getMyPermissions` (menu built from permissions, DES-041); the API enforces access exactly as for the web.
- Attachments through `uploadFile` with size and type limits.
- Stock engine rules (FEFO, no negative stock) enforced server-side, so the offline sync endpoint (PH-6) can re-check them (SD-112).

## Headings this file will need in PH-6 (template structure kept)
## 1. Scope items
Not applicable for PH-1.
## 2. Screens and navigation
Not applicable for PH-1.
## 3. Device capabilities and permissions
Not applicable for PH-1 (camera scanning, push notifications, secure storage, screen protection in PH-6).
## 4. Offline, sync and connectivity
Not applicable for PH-1 (billing, stall billing and stock scans only, SD-112).
## 5. Backward compatibility
- Minimum supported app version: none yet (first release in PH-6); sessions already record `appVersion`.
- API version used by the app: `v1`.
- Forced-update behaviour: decided in PH-6.
- Old versions stay supported until: decided in PH-6.
## 6. Coding standards
Not applicable for PH-1 (boilerplate rules, SD-111, profile `stack-flutter`).
## 7. Code review guidelines
Not applicable for PH-1.
## 8. Automated test scenarios (headless: unit and component/widget tests)
Not applicable for PH-1.
## 9. Manual device test checklist (run by the user on a real device or emulator)
Not applicable for PH-1.
## 10. Release (build artifacts only)
Not applicable for PH-1.
