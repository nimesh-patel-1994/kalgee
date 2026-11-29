using Kalgee.Domain.Companies;
using Kalgee.Domain.Subscriptions;
using Kalgee.Infrastructure.Jobs;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kalgee.Infrastructure.Persistence.Configurations;

// Tables and indexes of TS-008 (tech-spec section 3.5). The unique plan-name index is in SchemaSql.

internal static class SubscriptionChecks
{
    public const string Cycle = "cycle in ('weekly', 'monthly', 'yearly')";
    public const string Statuses = "('trial', 'active', 'grace', 'expired', 'paused', 'cancelled')";
}

internal sealed class PlanConfiguration : IEntityTypeConfiguration<Plan>
{
    public void Configure(EntityTypeBuilder<Plan> builder)
    {
        builder.ToTable("plans", t => t.HasCheckConstraint("ck_plans_plan_type", "plan_type in ('inventory', 'inventory_ecommerce')"));
        builder.ConfigureEntity();
        builder.Property(p => p.Name).HasMaxLength(Plan.MaxNameLength).IsRequired();
        builder.Property(p => p.PlanType).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<PlanType>(v)).IsRequired();
        builder.HasMany(p => p.Cycles).WithOne().HasForeignKey(c => c.PlanId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(p => p.Cycles).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class PlanCycleConfiguration : IEntityTypeConfiguration<PlanCycle>
{
    public void Configure(EntityTypeBuilder<PlanCycle> builder)
    {
        builder.ToTable("plan_cycles", t =>
        {
            t.HasCheckConstraint("ck_plan_cycles_cycle", SubscriptionChecks.Cycle);
            t.HasCheckConstraint("ck_plan_cycles_price", "price >= 0");
            t.HasCheckConstraint("ck_plan_cycles_days", "trial_days >= 0 and grace_days >= 0");
        });
        builder.ConfigureEntity();
        builder.Ignore(c => c.Terms);
        builder.Property(c => c.Cycle).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<BillingCycle>(v)).IsRequired();
        builder.Property(c => c.Price).HasPrecision(18, 2);
        builder.Property(c => c.Modules).IsRequired();
        builder.HasIndex(c => new { c.PlanId, c.Cycle }).IsUnique().HasDatabaseName("ux_plan_cycles_plan_cycle");
    }
}

internal sealed class SubscriptionConfiguration : IEntityTypeConfiguration<Subscription>
{
    public void Configure(EntityTypeBuilder<Subscription> builder)
    {
        builder.ToTable("subscriptions", t =>
        {
            t.HasCheckConstraint("ck_subscriptions_cycle", SubscriptionChecks.Cycle);
            t.HasCheckConstraint("ck_subscriptions_status", "status in " + SubscriptionChecks.Statuses);
            t.HasCheckConstraint("ck_subscriptions_price", "price >= 0");
            t.HasCheckConstraint("ck_subscriptions_grace_days", "grace_days >= 0");
        });
        builder.ConfigureEntity();
        builder.Property(s => s.Cycle).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<BillingCycle>(v)).IsRequired();
        builder.Property(s => s.Status).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<SubscriptionStatus>(v)).IsRequired();
        builder.Property(s => s.Price).HasPrecision(18, 2);
        builder.Property(s => s.Modules).IsRequired();
        builder.HasOne<Company>().WithMany().HasForeignKey(s => s.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Plan>().WithMany().HasForeignKey(s => s.PlanId).OnDelete(DeleteBehavior.Restrict);

        // Named indexes, because two of them start with the company.
        builder.HasIndex(s => s.CompanyId, "ux_subscriptions_company_current").HasDatabaseName("ux_subscriptions_company_current").IsUnique().HasFilter("status in ('trial', 'active', 'grace', 'paused')");
        builder.HasIndex(s => new { s.CompanyId, s.CreatedAt }, "ix_subscriptions_company_created").HasDatabaseName("ix_subscriptions_company_created").IsDescending(false, true);
        builder.HasIndex(s => new { s.Status, s.EndDate }, "ix_subscriptions_status_end").HasDatabaseName("ix_subscriptions_status_end");
    }
}

internal sealed class SubscriptionEventConfiguration : IEntityTypeConfiguration<SubscriptionEvent>
{
    public void Configure(EntityTypeBuilder<SubscriptionEvent> builder)
    {
        builder.ToTable("subscription_events", t =>
        {
            t.HasCheckConstraint("ck_subscription_events_from", "from_status in " + SubscriptionChecks.Statuses);
            t.HasCheckConstraint("ck_subscription_events_to", "to_status in " + SubscriptionChecks.Statuses);
        });
        builder.ConfigureEntity();
        builder.Property(e => e.Action).HasMaxLength(20).IsRequired();
        builder.Property(e => e.FromStatus).HasConversion(v => EnumText.ToDb(v!.Value), v => EnumText.Parse<SubscriptionStatus>(v));
        builder.Property(e => e.ToStatus).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<SubscriptionStatus>(v)).IsRequired();
        builder.Property(e => e.Details).HasColumnType("jsonb").IsRequired();
        builder.Property(e => e.Reason).HasMaxLength(CompanyStatusChange.MaxReasonLength).IsRequired();
        builder.HasOne<Company>().WithMany().HasForeignKey(e => e.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Subscription>().WithMany().HasForeignKey(e => e.SubscriptionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => new { e.CompanyId, e.OccurredAt }).IsDescending(false, true).HasDatabaseName("ix_subscription_events_company_occurred");
    }
}

internal sealed class JobRunConfiguration : IEntityTypeConfiguration<JobRun>
{
    public void Configure(EntityTypeBuilder<JobRun> builder)
    {
        builder.ToTable("job_runs");
        builder.ConfigureEntity();
        builder.Property(r => r.Job).HasMaxLength(64).IsRequired();
        builder.Property(r => r.Counts).HasColumnType("jsonb");
        builder.HasIndex(r => new { r.Job, r.StartedAt }).IsDescending(false, true).HasDatabaseName("ix_job_runs_job_started");
    }
}
