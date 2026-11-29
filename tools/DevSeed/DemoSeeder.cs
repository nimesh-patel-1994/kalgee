using Kalgee.Application.Auth;
using Kalgee.Application.Common;
using Kalgee.Application.Users;
using Kalgee.Domain.Access;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Tax;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.DevSeed;

/// <summary>One made-up company: its Admin, and one staff member holding one staff role.</summary>
public sealed record DemoCompany(string Name, string Pan, string StateCode, string City, string Pincode, string AdminName, string AdminEmail, string StaffName, string StaffEmail);

/// <summary>
/// Writes the demo companies. A company whose PAN is already there is left untouched, so the tool can be run again.
/// shortcut(BE-020): no status history row, because no Super Admin is acting; upgrade if the demo script needs the history.
/// </summary>
public sealed class DemoSeeder
{
    private const string StaffRoleName = "Store assistant";

    private readonly IServiceScopeFactory _scopes;

    public DemoSeeder(IServiceScopeFactory scopes)
    {
        _scopes = scopes;
    }

    /// <summary>Invented names, registration numbers and addresses; example.test addresses receive no mail.</summary>
    public static IReadOnlyList<DemoCompany> Companies { get; } =
    [
        new("Demo Grains Co", "DEMOG1001A", "24", "Sample City", "380001", "Anika Demo", "admin@demo-grains.example.test", "Ravi Demo", "staff@demo-grains.example.test"),
        new("Demo Spice House", "DEMOS2002B", "27", "Test Nagar", "400001", "Kabir Demo", "admin@demo-spice.example.test", "Isha Demo", "staff@demo-spice.example.test"),
    ];

    /// <returns>The companies that were created now.</returns>
    public async Task<IReadOnlyList<DemoCompany>> SeedAsync(string password, CancellationToken cancellationToken)
    {
        // Checked for every account before anything is written.
        foreach (var email in Companies.SelectMany(c => new[] { c.AdminEmail, c.StaffEmail }))
        {
            if (PasswordPolicy.Check(password, email, null) is { } reason)
            {
                throw new ArgumentException(reason, nameof(password));
            }
        }

        var created = new List<DemoCompany>();
        foreach (var demo in Companies)
        {
            if (await SeedCompanyAsync(demo, password, cancellationToken))
            {
                created.Add(demo);
            }
        }

        return created;
    }

    private async Task<bool> SeedCompanyAsync(DemoCompany demo, string password, CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<IAppDbContext>();
        if (await db.Companies.AnyAsync(c => c.Pan == demo.Pan, cancellationToken))
        {
            return false;
        }

        var first14 = demo.StateCode + demo.Pan + "1Z";
        var gstin = Gstin.Parse(first14 + Gstin.CheckCharacter(first14), out _)
            ?? throw new InvalidOperationException($"The demo GSTIN of {demo.Name} is not valid.");
        var company = new Company(
            new CompanyProfile(demo.Name, "1 Demo Street", null, demo.City, demo.Pincode, demo.AdminEmail, "+919800000000"),
            gstin,
            CompanyStatus.Active);

        // The tenant guard stamps the rows below with this company.
        services.GetRequiredService<RequestContext>().CompanyId = company.Id;
        var accounts = services.GetRequiredService<UserAccountService>();
        var hasher = services.GetRequiredService<IPasswordHasher>();
        var now = services.GetRequiredService<IClock>().UtcNow;

        // All of a company or nothing.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        db.Companies.Add(company);
        var role = new Role(StaffRoleName);
        db.Roles.Add(role);
        db.RolePermissions.AddRange(
            new RolePermission(company.Id, role.Id, ModuleCatalogue.Staff, PermissionAction.View),
            new RolePermission(company.Id, role.Id, ModuleCatalogue.Roles, PermissionAction.View));
        await db.SaveChangesAsync(cancellationToken);

        await accounts.CreateCompanyUserAsync(
            company.Id,
            RoleKind.CompanyAdmin,
            demo.AdminName,
            demo.AdminEmail,
            null,
            user =>
            {
                user.AssignAdminRole(AdminRole.FullAccessId);
                user.SetPassword(hasher.Hash(password), now, activateInvited: true);
            },
            cancellationToken);
        await accounts.CreateCompanyUserAsync(
            company.Id,
            RoleKind.Staff,
            demo.StaffName,
            demo.StaffEmail,
            null,
            user =>
            {
                user.SetPassword(hasher.Hash(password), now, activateInvited: true);
                db.UserRoles.Add(new UserRole(company.Id, user.Id, role.Id));
            },
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
