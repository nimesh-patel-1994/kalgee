using Kalgee.Application.Common.Idempotency;
using Kalgee.Infrastructure;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Kalgee.DevSeed;

/// <summary>
/// Development demo data. Run it after the migrations (start.cmd applies them) with DOTNET_ENVIRONMENT=Development,
/// ConnectionStrings__Default (a local database) and DevSeed__Password (the sign-in password of every demo account):
/// <c>dotnet run --project tools/DevSeed</c>.
/// </summary>
public static class DevSeedApp
{
    private const string PasswordKey = "DevSeed:Password";

    public static Task<int> Main(string[] args) => RunAsync(args, Console.Out);

    /// <returns>0 when the demo data is there, 1 when the tool refused to run.</returns>
    public static async Task<int> RunAsync(string[] args, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(output);
        var builder = Host.CreateApplicationBuilder(args);
        builder.Logging.AddFilter("Microsoft", LogLevel.Warning);

        if (DevSeedGuard.Refusal(builder.Environment.EnvironmentName, builder.Configuration.GetConnectionString("Default")) is { } refusal)
        {
            await output.WriteLineAsync("Nothing seeded. " + refusal);
            return 1;
        }

        var password = builder.Configuration[PasswordKey]; // secret-scan:ignore (read from configuration)
        if (string.IsNullOrEmpty(password))
        {
            await output.WriteLineAsync("Nothing seeded. Set DevSeed__Password (the password of the demo accounts).");
            return 1;
        }

        // The purchasing services build the notification service, whose options insist on a signing key. This tool signs no token: a throwaway key per run.
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Auth:SigningKey"] = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48)) });
        builder.Services.AddInfrastructure(builder.Configuration);
        // Outside a request there is no Idempotency-Key, so the posting services (opening stock, adjustments, approvals) store nothing.
        builder.Services.AddScoped<IIdempotencyContext, NoIdempotencyContext>();
        builder.Services.AddSingleton<DemoSeeder>();
        builder.Services.AddSingleton<PurchasingSampleSeeder>();
        // The host is never started, so none of the background services of the API runs here.
        using var host = builder.Build();
        IReadOnlyList<DemoCompany> created;
        bool purchasing;
        try
        {
            created = await host.Services.GetRequiredService<DemoSeeder>().SeedAsync(password, CancellationToken.None);
            purchasing = await host.Services.GetRequiredService<PurchasingSampleSeeder>().SeedAsync(DemoSeeder.Companies[0], CancellationToken.None);
        }
        catch (ArgumentException refused) when (refused.ParamName == "password")
        {
            await output.WriteLineAsync("Nothing seeded. " + refused.Message);
            return 1;
        }

        foreach (var company in created)
        {
            await output.WriteLineAsync($"Created {company.Name}: Admin {company.AdminEmail}, staff {company.StaffEmail}");
        }

        if (purchasing)
        {
            await output.WriteLineAsync($"Created sample purchasing records for {DemoSeeder.Companies[0].Name}.");
        }

        await output.WriteLineAsync(created.Count == 0 ? "The demo companies are already there." : "Sign in with the password you set in DevSeed__Password.");
        return 0;
    }

    private sealed class NoIdempotencyContext : IIdempotencyContext
    {
        public Task CompleteInTransactionAsync(int status, object? body, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task CompleteWithProblemInTransactionAsync(Exception refusal, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
