using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Stock;
using Kalgee.Domain.Sales;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Sales;

/// <summary>Reads of customers; the tenant filter limits every query to the caller's company.</summary>
public sealed class CustomerQueryService
{
    private readonly IAppDbContext _db;

    public CustomerQueryService(IAppDbContext db)
    {
        _db = db;
    }

    /// <summary>TS-030.Q3: by name; <c>q</c> matches the name, the mobile number or the start of the GSTIN. Active ones unless asked otherwise.</summary>
    public async Task<PageResult<CustomerDto>> ListAsync(CustomerQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        var active = query.Active ?? true;
        var customers = _db.Customers.AsNoTracking().Where(c => c.Active == active);
        if (ContractEnums.Parse<CustomerType>(query.CustomerType, "customerType") is { } type)
        {
            customers = customers.Where(c => c.CustomerType == type);
        }

#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        if (SearchTerm.Parse(query.Q) is { } term)
        {
            customers = customers.Where(c => c.Name.ToLower().Contains(term) || c.Mobile!.Contains(term) || c.Gstin!.ToLower().StartsWith(term));
        }

        var total = await customers.LongCountAsync(cancellationToken);
        var rows = await customers.OrderBy(c => c.Name.ToLower()).ThenBy(c => c.Id).Skip(page.Skip).Take(page.PageSize)
            .ToListAsync(cancellationToken);
#pragma warning restore CA1304, CA1311, CA1862
        return PageResult<CustomerDto>.From([.. rows.Select(ToDto)], page, total);
    }

    /// <summary>The customer with what is receivable from them (positive) or their credit (negative), TS-032 step 4.</summary>
    public async Task<CustomerDto> GetAsync(Guid customerId, CancellationToken cancellationToken)
    {
        var customer = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == customerId, cancellationToken) ?? throw new NotFoundException();
        var balances = await ReceivableBalances.ReceivablesAsync(_db, [customer.Id], cancellationToken);
        return ToDto(customer) with { Balance = balances.GetValueOrDefault(customer.Id) };
    }

    internal static CustomerDto ToDto(Customer c)
    {
        var shipping = c.ShippingStateCode is null && c.ShippingLine1 is null && c.ShippingLine2 is null && c.ShippingCity is null && c.ShippingPincode is null
            ? null
            : new CustomerAddressDto
            {
                Line1 = c.ShippingLine1,
                Line2 = c.ShippingLine2,
                City = c.ShippingCity,
                Pincode = c.ShippingPincode,
                StateCode = c.ShippingStateCode,
            };
        return new CustomerDto(c.Id, c.Name, c.StateCode, c.Active, c.Version)
        {
            Mobile = c.Mobile,
            Email = c.Email,
            Gstin = c.Gstin,
            BillingAddress = new CustomerAddressDto
            {
                Line1 = c.BillingLine1,
                Line2 = c.BillingLine2,
                City = c.BillingCity,
                Pincode = c.BillingPincode,
                StateCode = c.StateCode,
            },
            ShippingAddress = shipping,
            CustomerType = c.CustomerType,
            PaymentTermsDays = c.PaymentTermsDays,
        };
    }
}
