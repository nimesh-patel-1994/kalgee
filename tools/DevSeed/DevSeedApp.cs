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

        builder.Services.AddInfrastructure(builder.Configuration);
        builder.Services.AddSingleton<DemoSeeder>();
        // The host is never started, so none of the background services of the API runs here.
        using var host = builder.Build();
        IReadOnlyList<DemoCompany> created;
        try
        {
            created = await host.Services.GetRequiredService<DemoSeeder>().SeedAsync(password, CancellationToken.None);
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

        await output.WriteLineAsync(created.Count == 0 ? "The demo companies are already there." : "Sign in with the password you set in DevSeed__Password.");
        return 0;
    }
}
