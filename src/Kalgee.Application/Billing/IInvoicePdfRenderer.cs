using Kalgee.Domain.Billing;

namespace Kalgee.Application.Billing;

/// <summary>Draws the PDF of an invoice from what the invoice itself stores (TS-010 step 5).</summary>
public interface IInvoicePdfRenderer
{
    byte[] Render(SubscriptionInvoice invoice);
}
