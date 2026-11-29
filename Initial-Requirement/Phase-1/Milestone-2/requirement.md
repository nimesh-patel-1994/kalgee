# MS-1.2: Subscriptions and platform administration

**Phase:** PH-1 | **Status:** ACTIVE 2026-11-29 14:57 | **Week:** 2 | **Work batches:** 4 (re-sized 2026-11-29) | **Points planned:** 30

## Goal and end-of-week demo
Plans, subscription lifecycle, limits, subscription invoices and Razorpay payments for the platform work; the Super Admin has the platform dashboard, settings, global categories and announcements.

## Work batches and how they connect
| Work batch | Title | Depends on | Produces for later batches |
|------------|-------|------------|----------------------------|
| WB-1.2.1 | Database least privilege, plans and subscription lifecycle | WB-1.1.4. | Database roles and grants; `plans`, `plan_cycles`, `subscriptions`, `subscription_events`, `job_runs`. |
| WB-1.2.2 | Plan limits, notifications and subscription invoices | WB-1.2.1. | `usage_counters`, `notifications`, `notification_preferences`, `platform_settings` (billing), `document_sequences`, `subscription_invoices`, `subscription_payments`. |
| WB-1.2.3 | Razorpay payments and platform administration | WB-1.2.2, WB-1.2.1. | `webhook_events`, `secret_values`, `announcements`, `announcement_dismissals`, `compliance_profiles`, `global_categories`, `offboarding_requests`. |
| WB-1.2.4 | Integration: subscriptions and platform (milestone demo) | WB-1.2.1 to WB-1.2.3. | Demo script and regression results |

```mermaid
flowchart LR
  B1["WB-1.2.1"] --> B2["WB-1.2.2"]
  B2 --> B3["WB-1.2.3"]
  B3 --> B4["WB-1.2.4"]
```

## Integration points
Each work batch builds on the tables, endpoints, services and screens of the batch before it (see "Depends on" and "Produces"); the last batch (WB-1.2.4) joins them into one end-to-end journey, runs the regression of earlier milestones and prepares the demo. Shared building blocks used across batches: the tenant filter and authorisation policy (MS-1.1), the audit log (WB-1.1.3), the import framework (WB-1.3.3) and the stock engine (WB-1.4.2).

## Complete requirement of the milestone
- **Database least privilege, plans and subscription lifecycle:** The API runs with a database role that cannot change the schema or rewrite the audit trail; the Super Admin defines plans and runs each company's subscription through its whole life, with automatic expiry and suspension.
- **Plan limits, notifications and subscription invoices:** Plan limits are enforced and each company's API use is metered and fairly limited; the platform notifies users in-app and by email; the Super Admin issues GST invoices for subscriptions and records manual payments.
- **Razorpay payments and platform administration:** Companies pay subscriptions online through the platform's own Razorpay; the Super Admin has the platform dashboard and reports, announcements, global categories, settings, activity log and company offboarding.
- **Integration: subscriptions and platform (milestone demo):** Trial → active → expiring → expired → suspended works with jobs, limits block correctly, payments renew subscriptions, the History panel names every id, and the demo is ready.

**Milestone acceptance:**
- Given a monthly plan ending today with 3 grace days, when the daily job runs on day 4 after the end, then the company becomes Suspended and its users cannot sign in.
- Given a plan with 5 staff, when the Company Admin creates the 6th staff user, then it is refused with the limit and an upgrade hint.
- Given a renewal, when payment succeeds and the webhook arrives with a valid signature, then the invoice is marked paid and the subscription is extended (Razorpay test mode is checked by hand).
- Given a maintenance notice, when any Company Admin signs in, then it is shown until dismissed.

## Specs approval
Gate G2 for this milestone: **approved 2026-11-29 14:51** (all four work batches). Specs are approved before the first batch; batches then run day by day without stopping except for failures.

## Definition of done (milestone)
Every work batch DONE or carried over with the developer's OK, the integration batch passed (end-to-end journey, smoke, regression of earlier milestones), the demo accepted.
