using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Api.Authorization;
using Kalgee.Domain.Access;
using Kalgee.Domain.Users;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using YamlDotNet.Serialization;

namespace Kalgee.IntegrationTests.Access;

public sealed class PermissionTests : AccessTestBase
{
    /// <summary>The company-admin routes that a 'login as' token may use too (TS-012 step 9; approvals: TS-017 step 6, SEC-BE-020).</summary>
    private static readonly string[] CompanySetupRoutes =
    [
        "/v1/company/profile", "/v1/company/settings", "/v1/company/master-configuration", "/v1/company/master-configuration/{featureCode}",
        "/v1/approvals", "/v1/approvals/{approvalId}/approve", "/v1/approvals/{approvalId}/reject",
        "/v1/purchase-orders/{purchaseOrderId}/approve", "/v1/purchase-orders/{purchaseOrderId}/reject",
    ];

    public PermissionTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-041")]
    public async Task StaffWithViewOnly_MayReadStaff_ButNotCreateEditOrDeactivate()
    {
        var viewer = await AddStaffAsync(CompanyA, "Vera Viewer", await AddRoleAsync(CompanyA, "Viewer", "staff:view"));
        var other = await AddStaffAsync(CompanyA, "Omar Other");
        using var client = await AsAsync(viewer);

        await ExpectAsync(client.GetAsync("/v1/staff"), HttpStatusCode.OK);
        await ExpectAsync(client.GetAsync($"/v1/staff/{other}"), HttpStatusCode.OK);
        await ExpectProblemAsync(CreateStaffAsync(client, "new.one@example.test", Guid.NewGuid()), 403, "forbidden");
        await ExpectProblemAsync(client.PatchAsJsonAsync($"/v1/staff/{other}", new { fullName = "Changed", version = 1 }), 403, "forbidden");
        await ExpectProblemAsync(client.PostAsJsonAsync($"/v1/staff/{other}/deactivate", new { version = 1 }), 403, "forbidden");
        Assert.Equal("Omar Other", (await UserRowAsync(other)).FullName);
    }

    [Fact]
    [Trait("Scenario", "BE-T-042")]
    public async Task AdminWithoutExport_CannotCreateARoleThatGrantsExport()
    {
        using var platform = await AsAsync(SuperAdminId);
        var limited = await ExpectAsync(
            platform.PostAsJsonAsync("/v1/platform/admin-roles", new { name = "No export", permissions = Permissions("roles:view", "roles:create", "products:view") }),
            HttpStatusCode.Created);
        await ChangeUserAsync(AshaId, u => u.AssignAdminRole(limited.GetProperty("id").GetGuid()));
        using var admin = await AsAsync(AshaId);

        using var refused = await admin.PostAsJsonAsync("/v1/roles", new { name = "Exporter", permissions = Permissions("products:view", "products:export") });

        await AssertProblemAsync(refused, 422, "permission-not-grantable");
        var body = await ReadJsonAsync(refused);
        Assert.Equal(["products:export"], body.GetProperty("errors").GetProperty("permissions").EnumerateArray().Select(e => e.GetString()));
        Assert.Contains("products:export", body.GetProperty("detail").GetString(), StringComparison.Ordinal);
        var pair = Assert.Single(body.GetProperty("refused").EnumerateArray());
        Assert.Equal("products", pair.GetProperty("module").GetString());
        Assert.Equal("export", pair.GetProperty("action").GetString());
        Assert.Equal(0, (await ExpectAsync(admin.GetAsync("/v1/roles"), HttpStatusCode.OK)).GetProperty("totalCount").GetInt32());
        await ExpectAsync(admin.PostAsJsonAsync("/v1/roles", new { name = "Reader", permissions = Permissions("products:view") }), HttpStatusCode.Created);
    }

    [Fact]
    [Trait("Scenario", "BE-T-044")]
    public async Task RoleChange_AppliesOnTheNextRequest()
    {
        var roleId = await AddRoleAsync(CompanyA, "Changing", "staff:view");
        using var staff = await AsAsync(await AddStaffAsync(CompanyA, "Nina Now", roleId));
        using var admin = await AsAsync(AshaId);
        await ExpectProblemAsync(staff.GetAsync("/v1/roles"), 403, "forbidden");
        var role = await ExpectAsync(admin.GetAsync($"/v1/roles/{roleId}"), HttpStatusCode.OK);

        await ExpectAsync(
            admin.PutAsJsonAsync($"/v1/roles/{roleId}", new { name = "Changing", permissions = Permissions("roles:view"), version = role.GetProperty("version").GetInt64() }),
            HttpStatusCode.OK);

        await ExpectAsync(staff.GetAsync("/v1/roles"), HttpStatusCode.OK);
        await ExpectProblemAsync(staff.GetAsync("/v1/staff"), 403, "forbidden");
        var mine = await ExpectAsync(staff.GetAsync("/v1/me/permissions"), HttpStatusCode.OK);
        Assert.Equal("staff", mine.GetProperty("roleKind").GetString());
        var permission = Assert.Single(mine.GetProperty("permissions").EnumerateArray());
        Assert.Equal("roles", permission.GetProperty("module").GetString());
    }

    [Fact]
    [Trait("Scenario", "BE-T-045")]
    public async Task EveryEndpoint_DeclaresTheAuthorisationOfTheContract_AndRefusesAUserLackingExactlyThatAction()
    {
        var contract = ContractOperations();
        var endpoints = Factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Select(e => new
            {
                Endpoint = e,
                Path = "/" + System.Text.RegularExpressions.Regex.Replace(e.RoutePattern.RawText!.Trim('/'), ":[a-z]+}", "}"),
                Method = e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Single(),
            })
            .Where(e => e.Path.StartsWith("/v1/", StringComparison.Ordinal) && !e.Path.StartsWith("/v1/test-", StringComparison.Ordinal))
            .ToList();
        var checkedCount = 0;
        var users = new Dictionary<string, Guid>();

        foreach (var item in endpoints)
        {
            var name = $"{item.Method} {item.Path}";
            Assert.True(contract.TryGetValue((item.Method!, item.Path), out var declared), $"{name} is not in the contract.");
            var policies = item.Endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy)
                .Where(p => p is not null && p != AuthorizationExtensions.NotImpersonatingPolicy).ToList();
            var anonymous = item.Endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;
            // A webhook has no signed-in caller: its signature is the authentication.
            Assert.True(anonymous == declared.Auth is "anonymous" or "webhook-signature", $"{name}: anonymous access differs from the contract.");
            if (declared.Permission is null)
            {
                string[] expected = declared.Auth switch { "super-admin" => ["SuperAdmin"], "impersonation" => ["Impersonation"], "company-admin" => [CompanySetupRoutes.Any(r => name.EndsWith(" " + r, StringComparison.Ordinal)) ? "CompanySetup" : "CompanyAdmin"], _ => [] };
                Assert.True(expected.SequenceEqual(policies), $"{name}: policies [{string.Join(", ", policies)}] do not match x-auth {declared.Auth}.");
                continue;
            }

            var permission = declared.Permission;
            // Import and export: the module is the entity of the route, or of the job it names (SEC-BE-018).
            if (permission.StartsWith('<'))
            {
                // The note after the action, as in 'create (and :edit when ...)', is not part of it.
                var action = permission[(permission.IndexOf(':', StringComparison.Ordinal) + 1)..].Split(' ')[0];
                Assert.Equal(["entity:" + action], policies);
                if (!item.Path.Contains("{entity}", StringComparison.Ordinal))
                {
                    // A job that is not one's own is "not found"; BE-T-147 checks the right on an own job.
                    continue;
                }

                permission = "brands:" + action;
            }
            else
            {
                Assert.Equal(["perm:" + permission], policies);
            }

            if (!users.TryGetValue(permission, out var userId))
            {
                var allButOne = ModuleCatalogue.Everything.Grants.Select(g => g.ToString()).Where(g => g != permission).ToArray();
                var roleId = await AddRoleAsync(CompanyA, "Without " + permission, allButOne);
                userId = users[permission] = await AddStaffAsync(CompanyA, "Lacks " + permission, roleId);
            }

            using var client = await AsAsync(userId);
            var url = System.Text.RegularExpressions.Regex.Replace(item.Path.Replace("{entity}", "brands", StringComparison.Ordinal), "{[^}]+}", Guid.NewGuid().ToString());
            // An upload route matches multipart bodies only; any other body is a 415 before the right is asked.
            var upload = item.Endpoint.Metadata.GetMetadata<IAcceptsMetadata>()?.ContentTypes.Contains("multipart/form-data") == true;
            using HttpContent content = upload ? new MultipartFormDataContent { { new StringContent("x"), "file", "x.csv" } } : JsonContent.Create(new { });
            using var request = new HttpRequestMessage(new HttpMethod(item.Method!), url) { Content = content };
            using var response = await client.SendAsync(request);
            Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"{name} without {permission}: {(int)response.StatusCode}.");
            checkedCount++;
        }

        // Roles (5), staff (6) and the audit trail (1): a new permission endpoint is picked up by itself.
        Assert.True(checkedCount >= 12, $"Only {checkedCount} permission endpoints were checked.");
    }

    [Fact]
    [Trait("Scenario", "BE-T-046")]
    public async Task PlatformEndpoints_RefuseCompanyUsers_AndProtectedRoutesRefuseAnonymousCallers()
    {
        var roleId = await AddRoleAsync(CompanyA, "Everything", [.. ModuleCatalogue.Everything.Grants.Select(g => g.ToString())]);
        using var staff = await AsAsync(await AddStaffAsync(CompanyA, "Paul Platform", roleId));
        using var admin = await AsAsync(AshaId);
        using var anonymous = Anonymous();
        var id = Guid.NewGuid();

        foreach (var client in new[] { staff, admin })
        {
            await ExpectProblemAsync(client.GetAsync("/v1/platform/admin-roles"), 403, "forbidden");
            await ExpectProblemAsync(client.GetAsync($"/v1/platform/admin-roles/{id}"), 403, "forbidden");
            await ExpectProblemAsync(client.PostAsJsonAsync("/v1/platform/admin-roles", new { name = "x", permissions = Array.Empty<object>() }), 403, "forbidden");
            await ExpectProblemAsync(client.PutAsJsonAsync($"/v1/platform/admin-roles/{id}", new { }), 403, "forbidden");
            await ExpectProblemAsync(client.DeleteAsync($"/v1/platform/admin-roles/{id}"), 403, "forbidden");
        }

        foreach (var path in new[] { "/v1/me", "/v1/me/permissions", "/v1/modules", "/v1/roles", "/v1/staff", "/v1/audit-log", $"/v1/files/{id}", "/v1/platform/admin-roles" })
        {
            await ExpectProblemAsync(anonymous.GetAsync(path), 401, "unauthenticated");
        }
    }

    [Fact]
    [Trait("Scenario", "BE-T-046")]
    public async Task SuperAdminWithoutACompany_HasNoCompanyPermissions()
    {
        using var platform = await AsAsync(SuperAdminId);

        await ExpectProblemAsync(platform.GetAsync("/v1/staff"), 403, "forbidden");
        await ExpectProblemAsync(platform.GetAsync("/v1/audit-log"), 403, "forbidden");
        var mine = await ExpectAsync(platform.GetAsync("/v1/me/permissions"), HttpStatusCode.OK);
        Assert.Equal("super_admin", mine.GetProperty("roleKind").GetString());
        Assert.Empty(mine.GetProperty("permissions").EnumerateArray());
        Assert.Empty(mine.GetProperty("enabledModules").EnumerateArray());
    }

    [Fact]
    [Trait("Scenario", "BE-T-047")]
    public async Task AdminRoles_SuperAdminManagesThem_AndTheCompanyAdminFollows()
    {
        using var platform = await AsAsync(SuperAdminId);
        using var admin = await AsAsync(AshaId);
        var withoutCreate = ModuleCatalogue.Everything.Grants.Select(g => g.ToString()).Where(g => g != "staff:create").ToArray();
        var created = await ExpectAsync(
            platform.PostAsJsonAsync("/v1/platform/admin-roles", new { name = "Starter", permissions = Permissions(withoutCreate) }),
            HttpStatusCode.Created);
        var id = created.GetProperty("id").GetGuid();
        await ExpectProblemAsync(platform.PostAsJsonAsync("/v1/platform/admin-roles", new { name = "STARTER", permissions = Array.Empty<object>() }), 409, "role-name-taken");
        await ChangeUserAsync(AshaId, u => u.AssignAdminRole(id));
        var staffRole = await AddRoleAsync(CompanyA, "Any", "staff:view", "staff:create");
        var staffId = await AddStaffAsync(CompanyA, "Sia Staff", staffRole);
        using var staff = await AsAsync(staffId);

        await ExpectProblemAsync(admin.GetAsync("/v1/platform/admin-roles"), 403, "forbidden");
        await ExpectProblemAsync(CreateStaffAsync(admin, "first@example.test", staffRole), 403, "forbidden");
        // The ceiling also applies at evaluation: the staff role grants create, the Company Admin no longer holds it.
        await ExpectProblemAsync(CreateStaffAsync(staff, "second@example.test", staffRole), 403, "forbidden");

        var list = await ExpectAsync(platform.GetAsync("/v1/platform/admin-roles"), HttpStatusCode.OK);
        Assert.Equal(2, list.GetProperty("totalCount").GetInt32());
        var read = await ExpectAsync(platform.GetAsync($"/v1/platform/admin-roles/{id}"), HttpStatusCode.OK);
        Assert.Equal(1, read.GetProperty("userCount").GetInt32());
        await ExpectProblemAsync(platform.DeleteAsync($"/v1/platform/admin-roles/{id}"), 409, "role-in-use");
        await ExpectProblemAsync(platform.DeleteAsync($"/v1/platform/admin-roles/{AdminRole.FullAccessId}"), 409, "system-role");

        var all = Permissions([.. ModuleCatalogue.Everything.Grants.Select(g => g.ToString())]);
        var version = read.GetProperty("version").GetInt64();
        await ExpectAsync(platform.PutAsJsonAsync($"/v1/platform/admin-roles/{id}", new { name = "Starter", permissions = all, version }), HttpStatusCode.OK);
        await ExpectProblemAsync(platform.PutAsJsonAsync($"/v1/platform/admin-roles/{id}", new { name = "Starter", permissions = all, version }), 409, "conflict-version");
        await ExpectAsync(CreateStaffAsync(admin, "third@example.test", staffRole), HttpStatusCode.Created);

        var unused = await ExpectAsync(platform.PostAsJsonAsync("/v1/platform/admin-roles", new { name = "Unused", permissions = Permissions("audit:view") }), HttpStatusCode.Created);
        await ExpectAsync(platform.DeleteAsync($"/v1/platform/admin-roles/{unused.GetProperty("id").GetGuid()}"), HttpStatusCode.NoContent);
    }

    [Fact]
    [Trait("Scenario", "BE-011")]
    public async Task Roles_Crud_ValidatesNamesActionsAndUse()
    {
        using var admin = await AsAsync(AshaId);
        var created = await ExpectAsync(
            admin.PostAsJsonAsync("/v1/roles", new { name = " Cashier ", permissions = Permissions("staff:view", "audit:view") }),
            HttpStatusCode.Created);
        var id = created.GetProperty("id").GetGuid();
        Assert.Equal("Cashier", created.GetProperty("name").GetString());
        await ExpectProblemAsync(admin.PostAsJsonAsync("/v1/roles", new { name = "cashier", permissions = Array.Empty<object>() }), 409, "role-name-taken");
        await ExpectProblemAsync(admin.PostAsJsonAsync("/v1/roles", new { name = "Bad", permissions = Permissions("roles:export") }), 400, "validation-failed");
        await ExpectProblemAsync(admin.PostAsJsonAsync("/v1/roles", new { name = "Bad", permissions = Permissions("nothing:view") }), 400, "validation-failed");

        var userId = await AddStaffAsync(CompanyA, "Hari Holder", id);
        var list = await ExpectAsync(admin.GetAsync("/v1/roles?q=cash&sort=-createdAt"), HttpStatusCode.OK);
        Assert.Equal(1, Assert.Single(list.GetProperty("items").EnumerateArray()).GetProperty("userCount").GetInt32());
        await ExpectProblemAsync(admin.DeleteAsync($"/v1/roles/{id}"), 409, "role-in-use");

        var staff = await ExpectAsync(admin.GetAsync($"/v1/staff/{userId}"), HttpStatusCode.OK);
        var spare = await AddRoleAsync(CompanyA, "Spare");
        await ExpectAsync(
            admin.PatchAsJsonAsync($"/v1/staff/{userId}", new { roleIds = new[] { spare }, version = staff.GetProperty("version").GetInt64() }),
            HttpStatusCode.OK);
        await ExpectAsync(admin.DeleteAsync($"/v1/roles/{id}"), HttpStatusCode.NoContent);
        await ExpectProblemAsync(admin.GetAsync($"/v1/roles/{id}"), 404, "not-found");

        var modules = await ExpectAsync(admin.GetAsync("/v1/modules?pageSize=100"), HttpStatusCode.OK);
        Assert.Equal(ModuleCatalogue.All.Count, modules.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    [Trait("Scenario", "BE-011")]
    public async Task StaffDelegate_CannotGrantOrManageBeyondTheirOwnPermissions()
    {
        var delegateRole = await AddRoleAsync(CompanyA, "Delegate", "roles:view", "roles:create", "staff:view", "staff:create", "staff:edit");
        var strongRole = await AddRoleAsync(CompanyA, "Strong", "products:delete");
        var strong = await AddStaffAsync(CompanyA, "Sam Strong", strongRole);
        var delegateId = await AddStaffAsync(CompanyA, "Dina Delegate", delegateRole);
        var weak = await AddStaffAsync(CompanyA, "Wim Weak");
        using var client = await AsAsync(delegateId);
        var strongVersion = (await UserRowAsync(strong)).Version;
        var weakVersion = (await UserRowAsync(weak)).Version;

        await ExpectProblemAsync(client.PostAsJsonAsync("/v1/roles", new { name = "More", permissions = Permissions("products:delete") }), 422, "permission-not-grantable");
        await ExpectProblemAsync(CreateStaffAsync(client, "up@example.test", strongRole), 422, "permission-not-grantable");
        await ExpectProblemAsync(client.PatchAsJsonAsync($"/v1/staff/{weak}", new { roleIds = new[] { strongRole }, version = weakVersion }), 422, "permission-not-grantable");
        await ExpectProblemAsync(client.PatchAsJsonAsync($"/v1/staff/{strong}", new { email = "taken.over@example.test", version = strongVersion }), 403, "forbidden");
        await ExpectProblemAsync(client.PostAsJsonAsync($"/v1/staff/{strong}/deactivate", new { version = strongVersion }), 403, "forbidden");
        await ExpectProblemAsync(client.PostAsJsonAsync($"/v1/staff/{delegateId}/deactivate", new { version = 1 }), 422, "cannot-manage-self");
        await ExpectAsync(client.PatchAsJsonAsync($"/v1/staff/{weak}", new { fullName = "Wim Renamed", version = weakVersion }), HttpStatusCode.OK);
    }

    [Fact]
    [Trait("Scenario", "BE-011")]
    public async Task RefusedPermission_IsRecordedInTheAuditTrail()
    {
        var staffId = await AddStaffAsync(CompanyA, "Noel None");
        using var client = await AsAsync(staffId);

        await ExpectProblemAsync(client.GetAsync("/v1/staff"), 403, "forbidden");

        var entry = Assert.Single(await AuditRowsAsync(), a => a.Action == "permission-denied");
        Assert.Equal(staffId, entry.ActorUserId);
        Assert.Equal(CompanyA, entry.CompanyId);
        Assert.Contains("GET /v1/staff", entry.Changes, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Scenario", "BE-011")]
    public async Task RepeatedRefusals_AreRecordedOncePerMinute_AndAFailedWriteStays403()
    {
        using var client = await AsAsync(await AddStaffAsync(CompanyA, "Rita Repeat"));
        async Task<int> RefuseAsync()
        {
            await ExpectProblemAsync(client.GetAsync("/v1/staff"), 403, "forbidden");
            return (await AuditRowsAsync()).Count(a => a.Action == "permission-denied");
        }

        await Factory.ExecuteAsOwnerAsync("alter table audit_log add constraint ck_test_refuse check (action <> 'permission-denied')");
        Assert.Equal(0, await RefuseAsync());
        await Factory.ExecuteAsOwnerAsync("alter table audit_log drop constraint ck_test_refuse");

        Assert.Equal(1, await RefuseAsync());
        Assert.Equal(1, await RefuseAsync());
        Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(2, await RefuseAsync());
    }

    private static Dictionary<(string Method, string Path), (string? Permission, string? Auth)> ContractOperations()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Kalgee.sln")))
        {
            dir = dir.Parent;
        }

        var yaml = new DeserializerBuilder().Build().Deserialize<object>(File.ReadAllText(Path.Combine(dir!.FullName, "docs", "api-contract.yaml")));
        var root = JsonElement.Parse(new SerializerBuilder().JsonCompatible().Build().Serialize(yaml));
        return root.GetProperty("paths").EnumerateObject()
            .SelectMany(path => path.Value.EnumerateObject().Select(op => (
                Key: (op.Name.ToUpperInvariant(), path.Name),
                Value: (
                    op.Value.TryGetProperty("x-permission", out var permission) ? permission.GetString() : null,
                    op.Value.TryGetProperty("x-auth", out var auth) ? auth.GetString() : null))))
            .ToDictionary(x => x.Key, x => (x.Value.Item1, x.Value.Item2));
    }
}
