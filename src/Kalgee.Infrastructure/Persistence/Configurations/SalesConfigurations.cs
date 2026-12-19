using Kalgee.Domain.Companies;
using Kalgee.Domain.Products;
using Kalgee.Domain.Purchasing;
using Kalgee.Domain.Sales;
using Kalgee.Domain.Stock;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kalgee.Infrastructure.Persistence.Configurations;

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("customers", t =>
        {
            t.HasCheckConstraint("ck_customers_customer_type", "customer_type in ('retail', 'wholesale')");
            t.HasCheckConstraint("ck_customers_payment_terms", "payment_terms_days >= 0 and payment_terms_days <= 365");
        });
        builder.ConfigureEntity();
        builder.Property(c => c.Name).HasMaxLength(Customer.MaxNameLength).IsRequired();
        builder.Property(c => c.Mobile).HasMaxLength(13);
        builder.Property(c => c.Email).HasMaxLength(Customer.MaxEmailLength);
        builder.Property(c => c.Gstin).HasMaxLength(Gstin.Length);
        builder.Property(c => c.StateCode).HasMaxLength(2).IsFixedLength().IsRequired();
        builder.Property(c => c.BillingLine1).HasMaxLength(Customer.MaxAddressLineLength);
        builder.Property(c => c.BillingLine2).HasMaxLength(Customer.MaxAddressLineLength);
        builder.Property(c => c.BillingCity).HasMaxLength(Customer.MaxCityLength);
        builder.Property(c => c.BillingPincode).HasMaxLength(6).IsFixedLength();
        builder.Property(c => c.ShippingLine1).HasMaxLength(Customer.MaxAddressLineLength);
        builder.Property(c => c.ShippingLine2).HasMaxLength(Customer.MaxAddressLineLength);
        builder.Property(c => c.ShippingCity).HasMaxLength(Customer.MaxCityLength);
        builder.Property(c => c.ShippingPincode).HasMaxLength(6).IsFixedLength();
        builder.Property(c => c.ShippingStateCode).HasMaxLength(2).IsFixedLength();
        builder.Property(c => c.CustomerType).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<CustomerType>(v)).IsRequired();
        builder.Property(c => c.PaymentTermsDays).HasColumnType("smallint");
        builder.HasOne<Company>().WithMany().HasForeignKey(c => c.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<GstState>().WithMany().HasForeignKey(c => c.StateCode).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<GstState>().WithMany().HasForeignKey(c => c.ShippingStateCode).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(c => new { c.CompanyId, c.Mobile }).HasFilter("mobile is not null").HasDatabaseName("ix_customers_company_mobile");
    }
}

internal sealed class SalesInvoiceConfiguration : IEntityTypeConfiguration<SalesInvoice>
{
    public void Configure(EntityTypeBuilder<SalesInvoice> builder)
    {
        builder.ToTable("sales_invoices", t =>
        {
            t.HasCheckConstraint(
                "ck_sales_invoices_bill_type", "bill_type in ('cash', 'credit', 'wholesale', 'retail', 'exhibition-sale', 'online-order')");
            t.HasCheckConstraint("ck_sales_invoices_invoice_type", "invoice_type in ('b2b', 'b2c')");
            t.HasCheckConstraint("ck_sales_invoices_status", "status in ('issued', 'cancelled')");
            t.HasCheckConstraint("ck_sales_invoices_supply_type", "supply_type in ('intra-state', 'inter-state')");
            t.HasCheckConstraint("ck_sales_invoices_source", "source in ('web', 'sync')");
            t.HasCheckConstraint("ck_sales_invoices_round_off", "round_off >= -0.50 and round_off <= 0.50");
            t.HasCheckConstraint("ck_sales_invoices_total", "grand_total >= 0");
            t.HasCheckConstraint("ck_sales_invoices_b2b", "invoice_type = 'b2c' or buyer_gstin is not null");
            t.HasCheckConstraint("ck_sales_invoices_walk_in", "customer_id is not null or bill_type in ('cash', 'retail', 'exhibition-sale')");
        });
        builder.ConfigureEntity();
        builder.Property(i => i.Number).HasMaxLength(SalesInvoice.MaxNumberLength).IsRequired();
        builder.Property(i => i.BillType)
            .HasConversion(v => EnumText.ToDb(v).Replace('_', '-'), v => EnumText.Parse<BillType>(v.Replace('-', '_')))
            .IsRequired();
        builder.Property(i => i.InvoiceType).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<InvoiceType>(v)).IsRequired();
        builder.Property(i => i.Status).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<SalesInvoiceStatus>(v)).IsRequired();
        builder.Property(i => i.Source).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<SalesSource>(v)).IsRequired();
        builder.Property(i => i.SupplyType)
            .HasConversion(v => EnumText.ToDb(v).Replace('_', '-'), v => EnumText.Parse<SupplyType>(v.Replace('-', '_')))
            .IsRequired();
        builder.Property(i => i.BuyerName).HasMaxLength(Customer.MaxNameLength).IsRequired();
        builder.Property(i => i.BuyerMobile).HasMaxLength(13);
        builder.Property(i => i.BuyerEmail).HasMaxLength(Customer.MaxEmailLength);
        builder.Property(i => i.BuyerGstin).HasMaxLength(Gstin.Length);
        builder.Property(i => i.BuyerAddress).HasMaxLength(SalesInvoiceRules.MaxAddressLength);
        builder.Property(i => i.BuyerStateCode).HasMaxLength(2).IsFixedLength();
        builder.Property(i => i.ShipToAddress).HasMaxLength(SalesInvoiceRules.MaxAddressLength);
        builder.Property(i => i.ShipToStateCode).HasMaxLength(2).IsFixedLength();
        builder.Property(i => i.SellerGstin).HasMaxLength(Gstin.Length).IsRequired();
        builder.Property(i => i.SellerStateCode).HasMaxLength(2).IsFixedLength().IsRequired();
        builder.Property(i => i.PlaceOfSupplyStateCode).HasMaxLength(2).IsFixedLength().IsRequired();
        builder.Property(i => i.TaxableTotal).HasPrecision(18, 2);
        builder.Property(i => i.CgstTotal).HasPrecision(18, 2);
        builder.Property(i => i.SgstTotal).HasPrecision(18, 2);
        builder.Property(i => i.IgstTotal).HasPrecision(18, 2);
        builder.Property(i => i.ChargesTotal).HasPrecision(18, 2);
        builder.Property(i => i.RoundOff).HasPrecision(4, 2);
        builder.Property(i => i.GrandTotal).HasPrecision(18, 2);
        builder.Property(i => i.Notes).HasMaxLength(SalesInvoiceRules.MaxNotesLength);
        builder.Property(i => i.TransporterName).HasMaxLength(100);
        builder.Property(i => i.TransporterId).HasMaxLength(15);
        builder.Property(i => i.VehicleNumber).HasMaxLength(15);
        builder.Property(i => i.EwayBillNumber).HasMaxLength(12);
        builder.Property(i => i.Irn).HasMaxLength(64);
        builder.Property(i => i.AckNumber).HasMaxLength(20);
        builder.Property(i => i.ProvisionalNumber).HasMaxLength(30);
        builder.Property(i => i.CancelReason).HasMaxLength(SalesInvoiceRules.MaxCancelReasonLength);
        builder.HasOne<Company>().WithMany().HasForeignKey(i => i.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Customer>().WithMany().HasForeignKey(i => i.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<GstState>().WithMany().HasForeignKey(i => i.PlaceOfSupplyStateCode).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<GstState>().WithMany().HasForeignKey(i => i.SellerStateCode).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<GstState>().WithMany().HasForeignKey(i => i.BuyerStateCode).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<GstState>().WithMany().HasForeignKey(i => i.ShipToStateCode).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DeliveryChallan>().WithMany().HasForeignKey(i => i.DeliveryChallanId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(i => new { i.CompanyId, i.Number }).IsUnique().HasDatabaseName("ux_sales_invoices_company_number");
        builder.HasIndex(i => new { i.CompanyId, i.InvoiceDate, i.Id }).IsDescending(false, true, true)
            .HasDatabaseName("ix_sales_invoices_company_date");
        builder.HasIndex(i => new { i.CompanyId, i.CustomerId, i.InvoiceDate, i.Id }).HasFilter("customer_id is not null")
            .HasDatabaseName("ix_sales_invoices_company_customer_date");
        builder.HasIndex(i => new { i.CompanyId, i.ClientId }).IsUnique().HasFilter("client_id is not null")
            .HasDatabaseName("ux_sales_invoices_company_client");
    }
}

internal sealed class SalesInvoiceLineConfiguration : IEntityTypeConfiguration<SalesInvoiceLine>
{
    public void Configure(EntityTypeBuilder<SalesInvoiceLine> builder)
    {
        builder.ToTable("sales_invoice_lines", t =>
        {
            t.HasCheckConstraint("ck_sales_invoice_lines_quantity", "quantity > 0 and rate >= 0 and discount >= 0 and taxable >= 0");
            t.HasCheckConstraint("ck_sales_invoice_lines_returned", "returned_qty >= 0 and returned_qty <= quantity");
            t.HasCheckConstraint("ck_sales_invoice_lines_tax_type", "tax_type in ('taxable', 'nil-rated', 'exempt', 'zero-rated')");
        });
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.BatchNumber).HasMaxLength(StockHolding.MaxNumberLength).IsRequired();
        builder.Property(l => l.ItemName).HasMaxLength(Product.MaxNameLength).IsRequired();
        builder.Property(l => l.HsnCode).HasMaxLength(8).IsRequired();
        builder.Property(l => l.UnitCode).HasMaxLength(10).IsRequired();
        builder.Property(l => l.Mrp).HasPrecision(18, 2);
        builder.Property(l => l.Quantity).HasPrecision(18, 3);
        builder.Property(l => l.ReturnedQty).HasPrecision(18, 3);
        builder.Property(l => l.Rate).HasPrecision(18, 4);
        builder.Property(l => l.Discount).HasPrecision(18, 2);
        builder.Property(l => l.TaxType)
            .HasConversion(v => EnumText.ToDb(v).Replace('_', '-'), v => EnumText.Parse<TaxType>(v.Replace('-', '_')))
            .IsRequired();
        builder.Property(l => l.Taxable).HasPrecision(18, 2);
        builder.Property(l => l.IgstRate).HasPrecision(5, 2);
        builder.Property(l => l.CgstRate).HasPrecision(6, 3);
        builder.Property(l => l.SgstRate).HasPrecision(6, 3);
        builder.Property(l => l.CgstAmount).HasPrecision(18, 2);
        builder.Property(l => l.SgstAmount).HasPrecision(18, 2);
        builder.Property(l => l.IgstAmount).HasPrecision(18, 2);
        builder.Property(l => l.LineTotal).HasPrecision(18, 2);
        builder.HasOne<Company>().WithMany().HasForeignKey(l => l.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SalesInvoice>().WithMany().HasForeignKey(l => l.SalesInvoiceId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Product>().WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockItem>().WithMany().HasForeignKey(l => l.StockItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockBatch>().WithMany().HasForeignKey(l => l.StockBatchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DeliveryChallanLine>().WithMany().HasForeignKey(l => l.DeliveryChallanLineId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(l => new { l.SalesInvoiceId, l.LineNo }).HasDatabaseName("ix_sales_invoice_lines_invoice");
    }
}

internal sealed class SalesInvoiceChargeConfiguration : IEntityTypeConfiguration<SalesInvoiceCharge>
{
    public void Configure(EntityTypeBuilder<SalesInvoiceCharge> builder)
    {
        builder.ToTable("sales_invoice_charges", t => t.HasCheckConstraint("ck_sales_invoice_charges_amount", "amount > 0"));
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Label).HasMaxLength(SalesInvoiceRules.MaxChargeLabelLength).IsRequired();
        builder.Property(c => c.Amount).HasPrecision(18, 2);
        builder.Property(c => c.IgstRate).HasPrecision(5, 2);
        builder.Property(c => c.CgstRate).HasPrecision(6, 3);
        builder.Property(c => c.SgstRate).HasPrecision(6, 3);
        builder.Property(c => c.CgstAmount).HasPrecision(18, 2);
        builder.Property(c => c.SgstAmount).HasPrecision(18, 2);
        builder.Property(c => c.IgstAmount).HasPrecision(18, 2);
        builder.HasOne<Company>().WithMany().HasForeignKey(c => c.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SalesInvoice>().WithMany().HasForeignKey(c => c.SalesInvoiceId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class InvoiceShareLinkConfiguration : IEntityTypeConfiguration<InvoiceShareLink>
{
    public void Configure(EntityTypeBuilder<InvoiceShareLink> builder)
    {
        builder.ToTable("invoice_share_links", t =>
        {
            t.HasCheckConstraint("ck_invoice_share_links_channel", "channel in ('link', 'whatsapp', 'sms', 'email')");
            t.HasCheckConstraint("ck_invoice_share_links_token_hash", "octet_length(token_hash) = 32");
        });
        builder.ConfigureEntity();
        builder.Property(l => l.TokenHash).IsRequired();
        builder.Property(l => l.Channel).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<ShareChannel>(v)).IsRequired();
        builder.Property(l => l.RecipientMasked).HasMaxLength(InvoiceShareLink.MaxRecipientLength);
        builder.HasOne<Company>().WithMany().HasForeignKey(l => l.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SalesInvoice>().WithMany().HasForeignKey(l => l.SalesInvoiceId).OnDelete(DeleteBehavior.Cascade);
        // No company_id: the hash is looked up before the tenant is known (SEC-BE-028).
        builder.HasIndex(l => l.TokenHash).IsUnique().HasDatabaseName("ux_invoice_share_links_token");
        builder.HasIndex(l => new { l.CompanyId, l.SalesInvoiceId, l.CreatedAt }).IsDescending(false, false, true)
            .HasDatabaseName("ix_invoice_share_links_company_invoice");
    }
}

internal sealed class CustomerReceiptConfiguration : IEntityTypeConfiguration<CustomerReceipt>
{
    public void Configure(EntityTypeBuilder<CustomerReceipt> builder)
    {
        builder.ToTable("customer_receipts", t =>
        {
            t.HasCheckConstraint("ck_customer_receipts_mode", "mode in ('cash', 'upi', 'card', 'bank', 'cheque')");
            t.HasCheckConstraint("ck_customer_receipts_amount", "amount > 0");
            t.HasCheckConstraint("ck_customer_receipts_allocated", "allocated_amount >= 0 and allocated_amount <= amount");
            t.HasCheckConstraint("ck_customer_receipts_party", "customer_id is not null or sales_invoice_id is not null");
        });
        builder.ConfigureEntity();
        builder.Ignore(r => r.UnallocatedAmount);
        builder.Property(r => r.Number).HasMaxLength(SalesInvoice.MaxNumberLength).IsRequired();
        builder.Property(r => r.Mode).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<PaymentMode>(v)).IsRequired();
        builder.Property(r => r.Reference).HasMaxLength(CustomerReceipt.MaxReferenceLength);
        builder.Property(r => r.Note).HasMaxLength(CustomerReceipt.MaxNoteLength);
        builder.Property(r => r.Amount).HasPrecision(18, 2);
        builder.Property(r => r.AllocatedAmount).HasPrecision(18, 2);
        builder.HasOne<Company>().WithMany().HasForeignKey(r => r.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Customer>().WithMany().HasForeignKey(r => r.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SalesInvoice>().WithMany().HasForeignKey(r => r.SalesInvoiceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(r => new { r.CompanyId, r.Number }).IsUnique().HasDatabaseName("ux_customer_receipts_company_number");
        builder.HasIndex(r => new { r.CompanyId, r.CustomerId, r.ReceivedOn, r.Id }).HasFilter("customer_id is not null")
            .HasDatabaseName("ix_customer_receipts_company_customer_date");
    }
}

internal sealed class ReceiptAllocationConfiguration : IEntityTypeConfiguration<ReceiptAllocation>
{
    public void Configure(EntityTypeBuilder<ReceiptAllocation> builder)
    {
        builder.ToTable("receipt_allocations", t => t.HasCheckConstraint("ck_receipt_allocations_amount", "amount > 0"));
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Amount).HasPrecision(18, 2);
        builder.HasOne<Company>().WithMany().HasForeignKey(a => a.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CustomerReceipt>().WithMany().HasForeignKey(a => a.CustomerReceiptId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SalesInvoice>().WithMany().HasForeignKey(a => a.SalesInvoiceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(a => new { a.CompanyId, a.SalesInvoiceId }).HasDatabaseName("ix_receipt_allocations_company_invoice");
        builder.HasIndex(a => new { a.CompanyId, a.CustomerReceiptId }).HasDatabaseName("ix_receipt_allocations_company_receipt");
    }
}

internal sealed class CreditNoteConfiguration : IEntityTypeConfiguration<CreditNote>
{
    public void Configure(EntityTypeBuilder<CreditNote> builder)
    {
        builder.ToTable("credit_notes", t =>
        {
            t.HasCheckConstraint("ck_credit_notes_invoice_type", "invoice_type in ('b2b', 'b2c')");
            t.HasCheckConstraint("ck_credit_notes_supply_type", "supply_type in ('intra-state', 'inter-state')");
            t.HasCheckConstraint("ck_credit_notes_round_off", "round_off >= -0.50 and round_off <= 0.50");
            t.HasCheckConstraint(
                "ck_credit_notes_amounts",
                "taxable_total >= 0 and cgst_total >= 0 and sgst_total >= 0 and igst_total >= 0 and grand_total >= 0");
        });
        builder.ConfigureEntity();
        builder.Property(n => n.Number).HasMaxLength(SalesInvoice.MaxNumberLength).IsRequired();
        builder.Property(n => n.Reason).HasMaxLength(CreditNote.MaxReasonLength).IsRequired();
        builder.Property(n => n.InvoiceType).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<InvoiceType>(v)).IsRequired();
        builder.Property(n => n.SupplyType)
            .HasConversion(v => EnumText.ToDb(v).Replace('_', '-'), v => EnumText.Parse<SupplyType>(v.Replace('-', '_')))
            .IsRequired();
        builder.Property(n => n.PlaceOfSupplyStateCode).HasMaxLength(2).IsFixedLength().IsRequired();
        builder.Property(n => n.TaxableTotal).HasPrecision(18, 2);
        builder.Property(n => n.CgstTotal).HasPrecision(18, 2);
        builder.Property(n => n.SgstTotal).HasPrecision(18, 2);
        builder.Property(n => n.IgstTotal).HasPrecision(18, 2);
        builder.Property(n => n.RoundOff).HasPrecision(4, 2);
        builder.Property(n => n.GrandTotal).HasPrecision(18, 2);
        builder.HasOne<Company>().WithMany().HasForeignKey(n => n.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SalesInvoice>().WithMany().HasForeignKey(n => n.SalesInvoiceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Customer>().WithMany().HasForeignKey(n => n.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<GstState>().WithMany().HasForeignKey(n => n.PlaceOfSupplyStateCode).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(n => new { n.CompanyId, n.Number }).IsUnique().HasDatabaseName("ux_credit_notes_company_number");
        builder.HasIndex(n => new { n.CompanyId, n.SalesInvoiceId }).HasDatabaseName("ix_credit_notes_company_invoice");
        builder.HasIndex(n => new { n.CompanyId, n.NoteDate, n.Id }).HasDatabaseName("ix_credit_notes_company_date");
        builder.HasIndex(n => new { n.CompanyId, n.CustomerId, n.NoteDate, n.Id }).HasFilter("customer_id is not null")
            .HasDatabaseName("ix_credit_notes_company_customer_date");
    }
}

internal sealed class CreditNoteLineConfiguration : IEntityTypeConfiguration<CreditNoteLine>
{
    public void Configure(EntityTypeBuilder<CreditNoteLine> builder)
    {
        builder.ToTable("credit_note_lines", t =>
            t.HasCheckConstraint(
                "ck_credit_note_lines_amounts", "quantity > 0 and taxable >= 0 and cgst_amount >= 0 and sgst_amount >= 0 and igst_amount >= 0"));
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.Quantity).HasPrecision(18, 3);
        builder.Property(l => l.Taxable).HasPrecision(18, 2);
        builder.Property(l => l.CgstAmount).HasPrecision(18, 2);
        builder.Property(l => l.SgstAmount).HasPrecision(18, 2);
        builder.Property(l => l.IgstAmount).HasPrecision(18, 2);
        builder.HasOne<Company>().WithMany().HasForeignKey(l => l.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CreditNote>().WithMany().HasForeignKey(l => l.CreditNoteId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<SalesInvoiceLine>().WithMany().HasForeignKey(l => l.SalesInvoiceLineId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class DeliveryChallanConfiguration : IEntityTypeConfiguration<DeliveryChallan>
{
    public void Configure(EntityTypeBuilder<DeliveryChallan> builder)
    {
        builder.ToTable("delivery_challans", t =>
        {
            t.HasCheckConstraint("ck_delivery_challans_purpose", "purpose in ('exhibition', 'on-approval', 'other')");
            t.HasCheckConstraint("ck_delivery_challans_status", "status in ('open', 'closed')");
            t.HasCheckConstraint("ck_delivery_challans_value", "value_total >= 0");
        });
        builder.ConfigureEntity();
        builder.Property(c => c.Number).HasMaxLength(SalesInvoice.MaxNumberLength).IsRequired();
        builder.Property(c => c.Purpose)
            .HasConversion(v => EnumText.ToDb(v).Replace('_', '-'), v => EnumText.Parse<ChallanPurpose>(v.Replace('-', '_')))
            .IsRequired();
        builder.Property(c => c.Status).HasConversion(v => EnumText.ToDb(v), v => EnumText.Parse<ChallanStatus>(v)).IsRequired();
        builder.Property(c => c.ConsigneeName).HasMaxLength(DeliveryChallan.MaxConsigneeNameLength).IsRequired();
        builder.Property(c => c.ConsigneeAddress).HasMaxLength(DeliveryChallan.MaxConsigneeAddressLength);
        builder.Property(c => c.ValueTotal).HasPrecision(18, 2);
        builder.Property(c => c.Notes).HasMaxLength(DeliveryChallan.MaxNotesLength);
        builder.HasOne<Company>().WithMany().HasForeignKey(c => c.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Customer>().WithMany().HasForeignKey(c => c.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(c => new { c.CompanyId, c.Number }).IsUnique().HasDatabaseName("ux_delivery_challans_company_number");
        builder.HasIndex(c => new { c.CompanyId, c.Status, c.ChallanDate }).IsDescending(false, false, true)
            .HasDatabaseName("ix_delivery_challans_company_status_date");
    }
}

internal sealed class DeliveryChallanLineConfiguration : IEntityTypeConfiguration<DeliveryChallanLine>
{
    public void Configure(EntityTypeBuilder<DeliveryChallanLine> builder)
    {
        builder.ToTable("delivery_challan_lines", t =>
        {
            t.HasCheckConstraint("ck_delivery_challan_lines_quantity", "quantity > 0 and rate >= 0");
            t.HasCheckConstraint(
                "ck_delivery_challan_lines_open", "invoiced_qty >= 0 and returned_qty >= 0 and invoiced_qty + returned_qty <= quantity");
        });
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Ignore(l => l.OpenQty);
        builder.Property(l => l.BatchNumber).HasMaxLength(StockHolding.MaxNumberLength).IsRequired();
        builder.Property(l => l.Quantity).HasPrecision(18, 3);
        builder.Property(l => l.Rate).HasPrecision(18, 4);
        builder.Property(l => l.InvoicedQty).HasPrecision(18, 3);
        builder.Property(l => l.ReturnedQty).HasPrecision(18, 3);
        builder.HasOne<Company>().WithMany().HasForeignKey(l => l.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DeliveryChallan>().WithMany().HasForeignKey(l => l.DeliveryChallanId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Product>().WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockItem>().WithMany().HasForeignKey(l => l.StockItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockBatch>().WithMany().HasForeignKey(l => l.StockBatchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(l => new { l.DeliveryChallanId, l.LineNo }).HasDatabaseName("ix_delivery_challan_lines_challan");
    }
}
