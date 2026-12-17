using Kalgee.Application.Audit;
using Kalgee.Application.Auth;
using Kalgee.Application.Billing;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Platform;
using Kalgee.Application.Secrets;
using Kalgee.Domain.Billing;
using Kalgee.Domain.CompanySetup;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.CompanySetup;

/// <summary>The settings of the company (TS-012 steps 3 to 5). The company, and with it the secret scope, comes from the request only.</summary>
public sealed class CompanySettingsService
{
    public const string BankAccountNumberName = "bank.accountNumber";

    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;
    private readonly ISecretStore _secrets;
    private readonly IAuditWriter _events;
    private readonly IIdleTimeoutResolver _idleTimeout;

    public CompanySettingsService(
        IAppDbContext db,
        ITenantContext tenant,
        ICurrentUser currentUser,
        IClock clock,
        ISecretStore secrets,
        IAuditWriter events,
        IIdleTimeoutResolver idleTimeout)
    {
        _db = db;
        _tenant = tenant;
        _currentUser = currentUser;
        _clock = clock;
        _secrets = secrets;
        _events = events;
        _idleTimeout = idleTimeout;
    }

    /// <summary>The saved settings, or the defaults with version 0 while nothing is saved.</summary>
    public async Task<CompanySettingsDto> GetAsync(CancellationToken cancellationToken)
    {
        var companyId = CompanyId();
        var saved = await _db.CompanySettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        var settings = saved ?? new CompanySettings();
        // Nothing is decrypted to show the number.
        var secrets = await _secrets.ListAsync(SecretScopes.Company(companyId), cancellationToken);
        // shortcut(BE-036): the example takes its financial year from the platform's calendar and April; upgrade with sales
        // numbering (PH-2), which follows the company's time zone and financial-year month.
        var example = InvoiceNumber.Format(settings.InvoicePrefix, InvoiceNumber.FinancialYear(PlatformCalendar.DateOf(_clock.UtcNow)), 1);
        return new CompanySettingsDto(
            new CompanyBankDto(SecretMaskDto.Of(secrets, BankAccountNumberName))
            {
                BankName = settings.BankName,
                Branch = settings.BankBranch,
                Ifsc = settings.BankIfsc,
                AccountHolder = settings.BankAccountHolder,
            },
            settings.InvoiceTemplate,
            settings.InvoicePrefix,
            example,
            [.. settings.ExpiryAlertDays.Select(d => (int)d)],
            settings.ApprovalValue,
            await _idleTimeout.GetMinutesAsync(companyId, cancellationToken),
            settings.RmcPriceBasis,
            new StockRulesDto(StockRules.Fefo, StockRules.NegativeStockAllowed),
            settings.Version)
        {
            FssaiLicenceNumber = settings.FssaiLicenceNumber,
            IdleTimeoutMinutes = settings.IdleTimeoutMinutes,
            PoApprovalValue = settings.PoApprovalValue,
            InvoiceTerms = settings.InvoiceTerms,
            UpiId = settings.UpiId,
            PrintBankOnInvoice = settings.PrintBankOnInvoice,
            UpdatedAt = saved?.UpdatedAt,
        };
    }

    /// <summary>Applies the fields that were sent; the first save makes the row.</summary>
    public async Task<CompanySettingsDto> UpdateAsync(CompanySettingsUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var companyId = CompanyId();
        if (request.BankAccountNumber is not null && !_secrets.IsConfigured)
        {
            throw new BusinessRuleException(BillingProblemCodes.SecretStoreNotConfigured, "The account number cannot be saved: the secret store is not set up.");
        }

        var settings = await _db.CompanySettings.FirstOrDefaultAsync(cancellationToken);
        var isNew = settings is null;
        settings ??= new CompanySettings();
        // 0 for a row that does not exist yet.
        RowVersion.Ensure(settings, request.Version);
        Apply(settings, request);
        if (isNew)
        {
            _db.CompanySettings.Add(settings);
        }
        else
        {
            // The row is written even when only the account number changed, so its version moves with every save.
            _db.Entry(settings).Property(s => s.InvoicePrefix).IsModified = true;
        }

        try
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
            if (request.BankAccountNumber is { } number)
            {
                await _secrets.SetAsync(SecretScopes.Company(companyId), BankAccountNumberName, number, cancellationToken);
            }

            await _db.SaveChangesAsync(cancellationToken);
            if (request.BankAccountNumber is not null)
            {
                await _events.WriteAsync(
                    new SecurityEvent(SecurityEvents.SecretSaved, _currentUser.UserId, companyId) { Target = BankAccountNumberName },
                    cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (isNew && UniqueViolationRetry.IsUniqueViolation(ex))
        {
            // Another first save made the row meanwhile.
            throw new ConflictException("conflict-version", "The record was changed by someone else. Reload and try again.");
        }

        _idleTimeout.Evict(companyId);
        return await GetAsync(cancellationToken);
    }

    private static void Apply(CompanySettings settings, CompanySettingsUpdateRequest request)
    {
        if (request.Has(nameof(request.FssaiLicenceNumber)))
        {
            settings.FssaiLicenceNumber = request.FssaiLicenceNumber;
        }

        if (request.Has(nameof(request.BankName)))
        {
            settings.BankName = request.BankName.TrimToNull();
        }

        if (request.Has(nameof(request.Branch)))
        {
            settings.BankBranch = request.Branch.TrimToNull();
        }

        if (request.Has(nameof(request.Ifsc)))
        {
            settings.BankIfsc = request.Ifsc;
        }

        if (request.Has(nameof(request.AccountHolder)))
        {
            settings.BankAccountHolder = request.AccountHolder.TrimToNull();
        }

        if (request.Has(nameof(request.PoApprovalValue)))
        {
            settings.PoApprovalValue = request.PoApprovalValue;
        }

        if (request.Has(nameof(request.IdleTimeoutMinutes)))
        {
            settings.IdleTimeoutMinutes = request.IdleTimeoutMinutes;
        }

        if (request.Has(nameof(request.InvoiceTerms)))
        {
            settings.InvoiceTerms = request.InvoiceTerms.TrimToNull();
        }

        if (request.Has(nameof(request.UpiId)))
        {
            settings.UpiId = request.UpiId.TrimToNull();
        }

        settings.PrintBankOnInvoice = request.PrintBankOnInvoice ?? settings.PrintBankOnInvoice;
        settings.InvoiceTemplate = request.InvoiceTemplate ?? settings.InvoiceTemplate;
        settings.InvoicePrefix = request.InvoicePrefix ?? settings.InvoicePrefix;
        settings.ApprovalValue = request.ApprovalValue ?? settings.ApprovalValue;
        settings.RmcPriceBasis = request.RmcPriceBasis ?? settings.RmcPriceBasis;
        if (request.ExpiryAlertDays is { } days)
        {
            settings.ExpiryAlertDays = [.. days.OrderDescending().Select(d => (short)d)];
        }
    }

    private Guid CompanyId() => _tenant.CompanyId ?? throw new ForbiddenException();
}
