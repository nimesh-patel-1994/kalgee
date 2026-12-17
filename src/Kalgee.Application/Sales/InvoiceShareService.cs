using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

using Kalgee.Application.Auth;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Sales;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kalgee.Application.Sales;

/// <summary>Configuration section <c>Share</c>.</summary>
public sealed class ShareOptions
{
    public const string SectionName = "Share";

    /// <summary>The public address of the API in shared links; never taken from the request's <c>Host</c> header (SEC-BE-028).</summary>
    public Uri? PublicBaseUrl { get; set; }
}

/// <summary>The share links of an invoice and its email (TS-031 steps 6 and 7).</summary>
public sealed partial class InvoiceShareService
{
    public const int EmailsPerDay = 200;

    private const string SharedPath = "/v1/shared/invoices/";
    private const int TokenBytes = 32;
    private const int SaveAttempts = 3;

    private readonly IAppDbContext _db;
    private readonly RequestContext _request;
    private readonly IClock _clock;
    private readonly IEmailSender _email;
    private readonly ShareOptions _options;
    private readonly ILogger<InvoiceShareService> _logger;

    public InvoiceShareService(
        IAppDbContext db, RequestContext request, IClock clock, IEmailSender email, IOptions<ShareOptions> options,
        ILogger<InvoiceShareService> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _db = db;
        _request = request;
        _clock = clock;
        _email = email;
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>The hash a token is stored and looked up by.</summary>
    public static byte[] HashOf(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    public async Task<PageResult<InvoiceShareLinkDto>> ListAsync(Guid salesInvoiceId, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        await InvoiceAsync(salesInvoiceId, cancellationToken);
        var rows = _db.InvoiceShareLinks.AsNoTracking().Where(l => l.SalesInvoiceId == salesInvoiceId);
        var total = await rows.LongCountAsync(cancellationToken);
        var links = await rows.OrderByDescending(l => l.CreatedAt).ThenByDescending(l => l.Id).Skip(request.Skip).Take(request.PageSize)
            .ToListAsync(cancellationToken);
        return PageResult<InvoiceShareLinkDto>.From([.. links.Select(ToDto)], request, total);
    }

    /// <param name="salesInvoiceId">The invoice.</param>
    /// <param name="request">Channel, mobile and lifetime.</param>
    /// <param name="key">
    /// The <c>Idempotency-Key</c>. The answer holds the token and is not stored, so the key also names the link: a retry of the same
    /// request gets the same link with a new token, and the token of the first answer stops working. A changed request with the key
    /// is refused before this runs.
    /// </param>
    /// <param name="cancellationToken">Cancellation.</param>
    public async Task<InvoiceShareLinkCreatedDto> CreateAsync(
        Guid salesInvoiceId, InvoiceShareLinkCreate request, Guid? key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var invoice = await InvoiceAsync(salesInvoiceId, cancellationToken);
        var company = await CompanyAsync(cancellationToken);
        var channel = request.Channel switch
        {
            ShareRequestChannel.Whatsapp => ShareChannel.Whatsapp,
            ShareRequestChannel.Sms => ShareChannel.Sms,
            _ => ShareChannel.Link,
        };
        var mobile = MobileNumber.Normalize(request.Mobile) ?? MobileNumber.Normalize(invoice.BuyerMobile);
        var token = NewToken();

        Guid? id = key is { } given
            ? new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"{_request.UserId:N}:{given:N}")).AsSpan(0, 16))
            : null;
        var link = id is null ? null : await _db.InvoiceShareLinks.FirstOrDefaultAsync(l => l.Id == id, cancellationToken);
        if (link is null)
        {
            var recipient = channel != ShareChannel.Link && mobile is not null ? IdentifierMasker.Mask(mobile) : null;
            link = Link(id, HashOf(token), salesInvoiceId, channel, recipient, request.ExpiresInDays);
            _db.InvoiceShareLinks.Add(link);
        }
        // A revoked link is not brought back with a new token; the other two hold when the key record is gone.
        else if (link.RevokedAt is not null || link.SalesInvoiceId != salesInvoiceId || link.Channel != channel)
        {
            throw new BusinessRuleException("idempotency-key-reused", "This Idempotency-Key was already used for a different request.");
        }
        else
        {
            link.TokenHash = HashOf(token);
        }

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (UniqueViolationRetry.IsUniqueViolation(ex))
        {
            throw new ConflictException("idempotency-in-progress", "A request with this Idempotency-Key is still running.");
        }

        var url = UrlOf(token);
        var message = ShareMessage.Build(invoice.Number, invoice.InvoiceDate, company.Name, invoice.GrandTotal, url);
        return new InvoiceShareLinkCreatedDto(link.Id, link.Channel, link.CreatedAt, link.ExpiresAt, link.OpenCount, url, message)
        {
            Recipient = link.RecipientMasked,
            RevokedAt = link.RevokedAt,
            LastOpenedAt = link.LastOpenedAt,
            WhatsappUrl = ShareMessage.WhatsappUrl(mobile, message),
            SmsUri = ShareMessage.SmsUri(mobile, message),
        };
    }

    public async Task RevokeAsync(Guid salesInvoiceId, Guid shareLinkId, CancellationToken cancellationToken)
    {
        var link = await _db.InvoiceShareLinks.FirstOrDefaultAsync(l => l.Id == shareLinkId && l.SalesInvoiceId == salesInvoiceId, cancellationToken)
            ?? throw new NotFoundException();
        for (var attempt = 1; ; attempt++)
        {
            link.Revoke(_clock.UtcNow);
            try
            {
                await _db.SaveChangesAsync(cancellationToken);
                return;
            }
            // An opening of the link moves the row version; revoking must not fail for that.
            catch (DbUpdateConcurrencyException) when (attempt < SaveAttempts)
            {
                await _db.Entry(link).ReloadAsync(cancellationToken);
            }
        }
    }

    public async Task<InvoiceEmailResultDto> EmailAsync(Guid salesInvoiceId, InvoiceEmailRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var companyId = _request.CompanyId ?? throw new ForbiddenException();
        var invoice = await InvoiceAsync(salesInvoiceId, cancellationToken);
        var to = request.To.TrimToNull() ?? invoice.BuyerEmail
            ?? throw new ValidationFailedException("to", "The buyer has no email address; enter one.");
        var company = await CompanyAsync(cancellationToken);
        var token = NewToken();
        var link = Link(null, HashOf(token), salesInvoiceId, ShareChannel.Email, IdentifierMasker.Mask(to), request.ExpiresInDays);

        await using (var transaction = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            await _db.LockInvoiceEmailsAsync(companyId, cancellationToken);
            var since = _clock.UtcNow.AddDays(-1);
            var recent = _db.InvoiceShareLinks.Where(l => l.Channel == ShareChannel.Email && l.CreatedAt > since);
            if (await recent.CountAsync(cancellationToken) >= EmailsPerDay)
            {
                var oldest = await recent.MinAsync(l => l.CreatedAt, cancellationToken);
                throw new TooManyRequestsException(
                    "email-limit-reached", $"Your company sent {EmailsPerDay} invoice emails in the last 24 hours. Try again later or copy the link.",
                    Math.Max(1, (int)Math.Ceiling((oldest - since).TotalSeconds)));
            }

            _db.InvoiceShareLinks.Add(link);
            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        var url = UrlOf(token);
        var message = ShareMessage.Build(invoice.Number, invoice.InvoiceDate, company.Name, invoice.GrandTotal, url);
        var sender = OneLine(company.Name);
        // The buyer's name greets the buyer only, not whoever else the user sends the link to.
        var greeted = string.Equals(to, invoice.BuyerEmail, StringComparison.OrdinalIgnoreCase) ? OneLine(invoice.BuyerName) : string.Empty;
        var sent = true;
        try
        {
            // The link is committed: a caller who goes away does not stop the email.
            await _email.SendAsync(
                new EmailMessage(to, greeted, EmailTemplate.InvoiceShare, url)
                {
                    Subject = $"Invoice {invoice.Number} from {sender}",
                    Text = message,
                    SenderName = sender,
                    ReplyTo = company.ContactEmail,
                },
                CancellationToken.None);
        }
#pragma warning disable CA1031 // whatever the mail server or its settings throw, the link still works
        catch (Exception ex)
#pragma warning restore CA1031
        {
            // The type only: the message of a mail error can hold the address.
            LogSendFailed(ex.GetType().Name, salesInvoiceId);
            sent = false;
        }

        return new InvoiceEmailResultDto(ToDto(link), sent);
    }

    private static InvoiceShareLinkDto ToDto(InvoiceShareLink link) =>
        new(link.Id, link.Channel, link.CreatedAt, link.ExpiresAt, link.OpenCount)
        {
            Recipient = link.RecipientMasked,
            RevokedAt = link.RevokedAt,
            LastOpenedAt = link.LastOpenedAt,
        };

    /// <summary>A stored name as it may go into an email: no line breaks or other control characters.</summary>
    private static string OneLine(string text) =>
        new string([.. text.Select(c => char.IsControl(c) || c is '\u2028' or '\u2029' ? ' ' : c)]).Trim();

    private static string NewToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));

    private InvoiceShareLink Link(Guid? id, byte[] hash, Guid salesInvoiceId, ShareChannel channel, string? recipient, int? days)
    {
        var expires = _clock.UtcNow.AddDays(days ?? InvoiceShareLink.DefaultDays);
        return id is { } named
            ? new InvoiceShareLink(named) { TokenHash = hash, SalesInvoiceId = salesInvoiceId, Channel = channel, RecipientMasked = recipient, ExpiresAt = expires }
            : new InvoiceShareLink { TokenHash = hash, SalesInvoiceId = salesInvoiceId, Channel = channel, RecipientMasked = recipient, ExpiresAt = expires };
    }

    private Uri UrlOf(string token)
    {
        var baseUrl = _options.PublicBaseUrl ?? throw new InvalidOperationException("Share:PublicBaseUrl is not configured.");
        return new Uri(baseUrl.GetLeftPart(UriPartial.Path).TrimEnd('/') + SharedPath + token);
    }

    private async Task<SalesInvoice> InvoiceAsync(Guid salesInvoiceId, CancellationToken cancellationToken) =>
        await _db.SalesInvoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == salesInvoiceId, cancellationToken)
            ?? throw new NotFoundException();

    private async Task<Domain.Companies.Company> CompanyAsync(CancellationToken cancellationToken)
    {
        var companyId = _request.CompanyId ?? throw new ForbiddenException();
        return await _db.Companies.AsNoTracking().FirstAsync(c => c.Id == companyId, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The invoice email failed with {ExceptionType} (invoice {SalesInvoiceId})")]
    private partial void LogSendFailed(string exceptionType, Guid salesInvoiceId);
}
