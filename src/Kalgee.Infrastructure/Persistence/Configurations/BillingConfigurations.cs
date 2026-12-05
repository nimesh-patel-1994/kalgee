using System.Text.Json;

using Kalgee.Domain.Billing;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Secrets;
using Kalgee.Domain.Subscriptions;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kalgee.Infrastructure.Persistence.Configurations;

// Tables and indexes of TS-010 (tech-spec section 3.5).

internal sealed class PlatformSettingConfiguration : IEntityTypeConfiguration<PlatformSetting>
{
    public void Configure(EntityTypeBuilder<PlatformSetting> builder)
    {
        builder.ToTable("platform_settings");
        builder.ConfigureEntity();
        // The section is the key (tech-spec 3.5).
        builder.HasKey(s => s.Section);
        builder.Property(s => s.Section).HasMaxLength(40);
        builder.Property(s => s.Value).HasColumnType("jsonb").IsRequired();
    }
}

internal sealed class DocumentSequenceConfiguration : IEntityTypeConfiguration<DocumentSequence>
{
    public void Configure(EntityTypeBuilder<DocumentSequence> builder)
    {
        builder.ToTable("document_sequences", t => t.HasCheckConstraint("ck_document_sequences_last_number", "last_number >= 0"));
        builder.ConfigureEntity();
        builder.Property(s => s.Scope).HasMaxLength(40).IsRequired();
        builder.Property(s => s.FinancialYear).HasColumnType("character(4)").IsRequired();
        builder.HasIndex(s => new { s.Scope, s.FinancialYear }).IsUnique().HasDatabaseName("ux_document_sequences");
    }
}

internal sealed class SubscriptionInvoiceConfiguration : IEntityTypeConfiguration<SubscriptionInvoice>
{
    public void Configure(EntityTypeBuilder<SubscriptionInvoice> builder)
    {
        builder.ToTable("subscription_invoices", t =>
        {
            t.HasCheckConstraint("ck_subscription_invoices_status", "status in ('issued', 'paid')");
            t.HasCheckConstraint("ck_subscription_invoices_period", "period_end >= period_start");
            t.HasCheckConstraint("ck_subscription_invoices_amounts", "tax_rate >= 0 and taxable_value >= 0 and cgst >= 0 and sgst >= 0 and igst >= 0 and total >= 0");
        });
        builder.ConfigureEntity();
        builder.Property(i => i.Number).HasMaxLength(InvoiceNumber.MaxLength).IsRequired();
        builder.Property(i => i.FinancialYear).HasColumnType("character(4)").IsRequired();
        builder.Property(i => i.Supplier).HasConversion(v => ToJson(v), v => FromJson(v)).HasColumnType("jsonb").IsRequired();
        builder.Property(i => i.Recipient).HasConversion(v => ToJson(v), v => FromJson(v)).HasColumnType("jsonb").IsRequired();
        builder.Property(i => i.PlaceOfSupply).HasColumnType("character(2)").IsRequired();
        builder.Property(i => i.Sac).HasMaxLength(8).IsRequired();
        builder.Property(i => i.TaxRate).HasPrecision(5, 2);
        builder.Property(i => i.TaxableValue).HasPrecision(18, 2);
        builder.Property(i => i.Cgst).HasPrecision(18, 2);
        builder.Property(i => i.Sgst).HasPrecision(18, 2);
        builder.Property(i => i.Igst).HasPrecision(18, 2);
        builder.Property(i => i.Total).HasPrecision(18, 2);
        builder.Property(i => i.Status).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<InvoiceStatus>(v)).IsRequired();
        builder.HasOne<Company>().WithMany().HasForeignKey(i => i.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Subscription>().WithMany().HasForeignKey(i => i.SubscriptionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(i => new { i.FinancialYear, i.Number }).IsUnique().HasDatabaseName("ux_subscription_invoices_fy_number");
        builder.HasIndex(i => new { i.SubscriptionId, i.PeriodStart }).IsUnique().HasDatabaseName("ux_subscription_invoices_period");
        builder.HasIndex(i => new { i.CompanyId, i.IssueDate }).IsDescending(false, true).HasDatabaseName("ix_subscription_invoices_company_issued");
        builder.HasIndex(i => new { i.Status, i.IssueDate }).IsDescending(false, true).HasDatabaseName("ix_subscription_invoices_status_issued");
    }

    private static string ToJson(InvoiceParty party) => JsonSerializer.Serialize(party, JsonSerializerOptions.Web);

    private static InvoiceParty FromJson(string json) => JsonSerializer.Deserialize<InvoiceParty>(json, JsonSerializerOptions.Web)!;
}

// Table and index of TS-022 step 4.
internal sealed class WebhookEventConfiguration : IEntityTypeConfiguration<WebhookEvent>
{
    public void Configure(EntityTypeBuilder<WebhookEvent> builder)
    {
        builder.ToTable("webhook_events", t => t.HasCheckConstraint("ck_webhook_events_outcome", "outcome in ('paid', 'failed', 'excess', 'ignored')"));
        builder.ConfigureEntity();
        builder.Property(e => e.Provider).HasMaxLength(20).IsRequired();
        builder.Property(e => e.EventId).HasMaxLength(100).IsRequired();
        builder.Property(e => e.EventType).HasMaxLength(100).IsRequired();
        builder.Property(e => e.Outcome).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<WebhookOutcome>(v)).IsRequired();
        builder.HasIndex(e => new { e.Provider, e.EventId }).IsUnique().HasDatabaseName("ux_webhook_events_provider_event");
    }
}

// Table and index of TS-011 step 1: the platform scope today, company scopes from WB-1.3.1.
internal sealed class SecretValueConfiguration : IEntityTypeConfiguration<SecretValue>
{
    public void Configure(EntityTypeBuilder<SecretValue> builder)
    {
        builder.ToTable("secret_values");
        builder.ConfigureEntity();
        builder.Property(s => s.Scope).HasMaxLength(60).IsRequired();
        builder.Property(s => s.Name).HasMaxLength(60).IsRequired();
        builder.Property(s => s.Ciphertext).IsRequired();
        builder.Property(s => s.Nonce).IsRequired();
        builder.Property(s => s.Tag).IsRequired();
        builder.Property(s => s.Last4).HasColumnName("last4").HasMaxLength(4);
        builder.HasIndex(s => new { s.Scope, s.Name }).IsUnique().HasDatabaseName("ux_secret_values_scope_name");
    }
}

internal sealed class SubscriptionPaymentConfiguration : IEntityTypeConfiguration<SubscriptionPayment>
{
    public void Configure(EntityTypeBuilder<SubscriptionPayment> builder)
    {
        builder.ToTable("subscription_payments", t =>
        {
            t.HasCheckConstraint("ck_subscription_payments_method", "method in ('manual', 'razorpay')");
            t.HasCheckConstraint("ck_subscription_payments_manual_method", "manual_method in ('bank-transfer', 'upi', 'cheque', 'cash', 'other')");
            t.HasCheckConstraint("ck_subscription_payments_status", "status in ('created', 'paid', 'failed', 'excess')");
            t.HasCheckConstraint("ck_subscription_payments_amount", "amount >= 0");
        });
        builder.ConfigureEntity();
        // The column `method` of tech-spec 3.5 is the channel; the way a manual payment was made has its own column.
        builder.Property(p => p.Channel).HasColumnName("method").HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<PaymentChannel>(v)).IsRequired();
        builder.Property(p => p.ManualMethod).HasConversion(
            v => PaymentMethodText.Of(v!.Value),
            v => EnumText.Parse<ManualPaymentMethod>(v.Replace("-", string.Empty, StringComparison.Ordinal)));
        builder.Property(p => p.Status).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<PaymentStatus>(v)).IsRequired();
        builder.Property(p => p.Amount).HasPrecision(18, 2);
        builder.Property(p => p.Reference).HasMaxLength(100);
        builder.HasOne<Company>().WithMany().HasForeignKey(p => p.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SubscriptionInvoice>().WithMany().HasForeignKey(p => p.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(p => new { p.CompanyId, p.PaidAt }).IsDescending(false, true).HasDatabaseName("ix_subscription_payments_company_paid");
        builder.HasIndex(p => p.InvoiceId).HasDatabaseName("ix_subscription_payments_invoice");
        builder.Property(p => p.RazorpayOrderId).HasMaxLength(100);
        builder.Property(p => p.RazorpayPaymentId).HasMaxLength(100);
        builder.HasIndex(p => p.RazorpayOrderId).IsUnique().HasFilter("razorpay_order_id is not null")
            .HasDatabaseName("ux_subscription_payments_razorpay_order");
        builder.HasIndex(p => p.RazorpayPaymentId).IsUnique().HasFilter("razorpay_payment_id is not null")
            .HasDatabaseName("ux_subscription_payments_razorpay_payment");
    }
}
