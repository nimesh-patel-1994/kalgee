using Kalgee.Application.Billing;
using Kalgee.Application.Secrets;
using Kalgee.Domain.Secrets;

using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.Infrastructure.Email;

/// <summary>The mail server to send through. The password never appears in text made from this record.</summary>
public sealed record SmtpSettings(string Host, int Port, string From, string? User = null, string? Password = null) // secret-scan:ignore (a parameter name)
{
    public override string ToString() => $"{Host}:{Port}";
}

/// <summary>The email settings saved in the platform settings (TS-011 step 2).</summary>
public interface ISavedSmtpSettings
{
    /// <summary>The saved server, or null while none is saved.</summary>
    Task<SmtpSettings?> FindAsync(CancellationToken cancellationToken);
}

/// <summary>Reads them for each message, so a change applies without a restart.</summary>
public sealed class SavedSmtpSettings : ISavedSmtpSettings
{
    private readonly IServiceScopeFactory _scopes;

    public SavedSmtpSettings(IServiceScopeFactory scopes)
    {
        _scopes = scopes;
    }

    public async Task<SmtpSettings?> FindAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        if (await scope.ServiceProvider.GetRequiredService<PlatformSettingsService>().FindEmailAsync(cancellationToken) is not { } email)
        {
            return null;
        }

        var password = email.User is null // secret-scan:ignore (a variable name)
            ? null
            : await scope.ServiceProvider.GetRequiredService<ISecretStore>()
                .ReadAsync(SecretValue.PlatformScope, SecretNames.Of(SecretName.SmtpPassword), cancellationToken);
        return new SmtpSettings(email.Host, email.Port, email.From, email.User, password);
    }
}
