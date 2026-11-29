using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

using Kalgee.Application.Auth;
using Kalgee.Application.Users;
using Kalgee.Domain.Access;
using Kalgee.Domain.Audit;
using Kalgee.Domain.Users;
using Kalgee.IntegrationTests.Auth;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Kalgee.IntegrationTests.Access;

/// <summary>
/// Two companies, each with a Company Admin (Asha for A, Chitra for B), the staff member Bharat in B and a Super Admin.
/// Clients are signed in with a real session and token, without going through the rate-limited login.
/// </summary>
public abstract class AccessTestBase : AuthTestBase
{
    protected AccessTestBase(PostgresFixture postgres)
        : base(postgres)
    {
    }

    protected Guid ChitraId { get; private set; }

    protected Guid SuperAdminId { get; private set; }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        ChitraId = await AddUserAsync(CompanyB, RoleKind.CompanyAdmin, "Chitra Admin", "chitra.admin@example.test", null);
        SuperAdminId = await InScopeAsync(async services =>
            (await services.GetRequiredService<UserAccountService>()
                .CreateSuperAdminAsync("Sam Super", "sam.super@example.test", Phrase, CancellationToken.None)).Id);
    }

    /// <summary>A client with a new session of the user.</summary>
    protected async Task<HttpClient> AsAsync(Guid userId)
    {
        var token = await InScopeAsync(async services =>
        {
            var db = services.GetRequiredService<TestDbContext>();
            var user = await db.Users.IgnoreQueryFilters().AsNoTracking().SingleAsync(u => u.Id == userId);
            var session = new UserSession(user.Id, user.CompanyId, "Test device", DevicePlatform.Web, Factory.Clock.UtcNow);
            db.UserSessions.Add(session);
            await db.SaveChangesAsync();
            return services.GetRequiredService<ITokenService>().Create(user, session.Id, Factory.Clock.UtcNow).Value;
        });
        return Bearer(token);
    }

    /// <summary>
    /// The Super Admin logged in as a company: claims <c>cid</c> and <c>act</c>. The token is signed here because the endpoint
    /// that issues it arrives with the platform companies.
    /// </summary>
    protected async Task<HttpClient> AsImpersonatingAsync(Guid userId, Guid companyId)
    {
        var token = await InScopeAsync(async services =>
        {
            var db = services.GetRequiredService<TestDbContext>();
            var session = new UserSession(userId, null, "Test device", DevicePlatform.Web, Factory.Clock.UtcNow);
            db.UserSessions.Add(session);
            await db.SaveChangesAsync();
            var auth = services.GetRequiredService<IOptions<AuthOptions>>().Value;
            var now = Factory.Clock.UtcNow.UtcDateTime;
            return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
            {
                Issuer = auth.Issuer,
                Audience = auth.Audience,
                Claims = new Dictionary<string, object>
                {
                    ["sub"] = userId.ToString(),
                    ["sid"] = session.Id.ToString(),
                    ["rk"] = "super_admin",
                    ["cid"] = companyId.ToString(),
                    ["act"] = userId.ToString(),
                },
                IssuedAt = now,
                NotBefore = now,
                Expires = now.AddMinutes(10),
                SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(auth.SigningKey)), SecurityAlgorithms.HmacSha256),
            });
        });
        return Bearer(token);
    }

    protected static object Permissions(params string[] grants) => grants
        .Select(g => g.Split(':'))
        .GroupBy(g => g[0])
        .Select(g => new { module = g.Key, actions = g.Select(x => x[1]).ToArray() })
        .ToArray();

    /// <summary>A staff role written straight to the database, so a test can set up any state.</summary>
    protected async Task<Guid> AddRoleAsync(Guid companyId, string name, params string[] grants)
    {
        await using var db = Factory.CreateDbContext(companyId);
        var role = new Role(name);
        db.Roles.Add(role);
        db.RolePermissions.AddRange(grants.Select(g => g.Split(':'))
            .Select(g => new RolePermission(companyId, role.Id, g[0], Enum.Parse<PermissionAction>(g[1], ignoreCase: true))));
        await db.SaveChangesAsync();
        return role.Id;
    }

    /// <summary>An active staff member of the company holding exactly these roles.</summary>
    protected async Task<Guid> AddStaffAsync(Guid companyId, string name, params Guid[] roleIds)
    {
        var email = name.Replace(' ', '.').Replace(':', '.') + "@example.test";
        var userId = await AddUserAsync(companyId, RoleKind.Staff, name, email, null);
        await using var db = Factory.CreateDbContext(companyId);
        db.UserRoles.AddRange(roleIds.Select(r => new UserRole(companyId, userId, r)));
        await db.SaveChangesAsync();
        return userId;
    }

    protected Task<List<AuditLogEntry>> AuditRowsAsync() => InScopeAsync(services =>
        services.GetRequiredService<TestDbContext>().AuditLog.IgnoreQueryFilters().AsNoTracking().OrderBy(a => a.OccurredAt).ThenBy(a => a.Id).ToListAsync());

    protected static async Task<JsonElement> ExpectAsync(Task<HttpResponseMessage> send, HttpStatusCode status)
    {
        using var response = await send;
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(status == response.StatusCode, $"Expected {(int)status}, got {(int)response.StatusCode}: {body}");
        return body.Length == 0 ? default : JsonElement.Parse(body);
    }

    protected static async Task ExpectProblemAsync(Task<HttpResponseMessage> send, int status, string code)
    {
        using var response = await send;
        await AssertProblemAsync(response, status, code);
    }

    protected static byte[] Png(int size)
    {
        var bytes = new byte[size];
        ((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]).CopyTo(bytes);
        return bytes;
    }

    protected static MultipartFormDataContent Upload(byte[] content, string fileName = "photo.png", string purpose = "avatar")
    {
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return new MultipartFormDataContent { { new StringContent(purpose), "purpose" }, { file, "file", fileName } };
    }

    protected static async Task<Guid> UploadAsync(HttpClient client)
    {
        using var form = Upload(Png(1024));
        return (await ExpectAsync(client.PostAsync("/v1/files", form), HttpStatusCode.Created)).GetProperty("id").GetGuid();
    }

    protected static Task<HttpResponseMessage> CreateStaffAsync(HttpClient client, string email, params Guid[] roleIds) =>
        client.PostAsJsonAsync("/v1/staff", new { fullName = "Dev Staff", email, roleIds });
}
