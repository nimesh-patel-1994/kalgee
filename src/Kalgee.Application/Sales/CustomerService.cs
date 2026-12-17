using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Sales;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Sales;

/// <summary>The commands on customers (TS-030 step 1). Duplicates are not checked here (WB-2.3.1).</summary>
public sealed class CustomerService
{
    private readonly IAppDbContext _db;

    public CustomerService(IAppDbContext db)
    {
        _db = db;
    }

    public async Task<CustomerDto> CreateAsync(CustomerWriteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var customer = new Customer { Name = string.Empty, StateCode = string.Empty };
        Apply(customer, request);
        _db.Customers.Add(customer);
        await _db.SaveChangesAsync(cancellationToken);
        return CustomerQueryService.ToDto(customer);
    }

    public async Task<CustomerDto> UpdateAsync(Guid customerId, CustomerUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var customer = await _db.Customers.FirstOrDefaultAsync(c => c.Id == customerId, cancellationToken) ?? throw new NotFoundException();
        RowVersion.Ensure(customer, request.Version);
        Apply(customer, request);
        customer.Active = request.Active;
        await _db.SaveChangesAsync(cancellationToken);
        return CustomerQueryService.ToDto(customer);
    }

    /// <summary>Ten digits are stored with <c>+91</c>.</summary>
    internal static string? Mobile(string? text) =>
        text.TrimToNull() is not { } mobile ? null : mobile.StartsWith('+') ? mobile : "+91" + mobile;

    /// <summary>The record a validated request describes.</summary>
    private static void Apply(Customer customer, CustomerWriteRequest request)
    {
        customer.Name = request.Name.Trim();
        customer.Mobile = Mobile(request.Mobile);
        customer.Email = request.Email.TrimToNull();
        customer.Gstin = Gstin.Parse(request.Gstin, out _)?.Value;
        customer.StateCode = CustomerWriteRequestValidator.StateCodes(request).First();
        customer.BillingLine1 = request.BillingAddress?.Line1.TrimToNull();
        customer.BillingLine2 = request.BillingAddress?.Line2.TrimToNull();
        customer.BillingCity = request.BillingAddress?.City.TrimToNull();
        customer.BillingPincode = request.BillingAddress?.Pincode.TrimToNull();
        customer.ShippingLine1 = request.ShippingAddress?.Line1.TrimToNull();
        customer.ShippingLine2 = request.ShippingAddress?.Line2.TrimToNull();
        customer.ShippingCity = request.ShippingAddress?.City.TrimToNull();
        customer.ShippingPincode = request.ShippingAddress?.Pincode.TrimToNull();
        customer.ShippingStateCode = request.ShippingAddress?.StateCode.TrimToNull();
        customer.CustomerType = request.CustomerType ?? CustomerType.Retail;
        customer.PaymentTermsDays = request.PaymentTermsDays;
    }
}
