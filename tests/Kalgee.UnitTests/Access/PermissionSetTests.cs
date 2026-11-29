using Kalgee.Application.Files;
using Kalgee.Domain.Access;
using Kalgee.Infrastructure.Persistence.Interceptors;

using static Kalgee.Domain.Access.PermissionAction;

namespace Kalgee.UnitTests.Access;

public class PermissionSetTests
{
    private static PermissionSet Set(params (string Module, PermissionAction Action)[] grants) =>
        new(grants.Select(g => new Grant(g.Module, g.Action)));

    [Fact]
    [Trait("Scenario", "BE-T-043")]
    public void EffectivePermissions_AreTheUnionOfTheRolesWithinTheAdminSet()
    {
        var first = Set(("staff", View), ("products", View));
        var second = Set(("products", View), ("products", Export));
        var admin = Set(("staff", View), ("products", View), ("products", Export));

        var union = first.Union(second);
        var reducedAdmin = Set(("products", View));

        Assert.Equal(["products:view", "products:export", "staff:view"], union.Intersect(admin).Grants.Select(g => g.ToString()));
        Assert.Equal(["products:view"], union.Intersect(reducedAdmin).Grants.Select(g => g.ToString()));
        Assert.True(union.IsSubsetOf(admin));
        Assert.False(union.IsSubsetOf(reducedAdmin));
        Assert.Equal(["products:export", "staff:view"], union.Except(reducedAdmin).Grants.Select(g => g.ToString()));
    }

    [Fact]
    [Trait("Scenario", "BE-011")]
    public void ModuleCatalogue_HasTheModulesOfTs003_AndNoExportOnRoles()
    {
        Assert.Equal(14, ModuleCatalogue.All.Count);
        Assert.False(ModuleCatalogue.Everything.Contains(ModuleCatalogue.Roles, Export));
        Assert.False(ModuleCatalogue.Everything.Contains(ModuleCatalogue.Staff, Delete));
        Assert.True(ModuleCatalogue.Everything.Contains("products", Export));
    }

    [Theory]
    [Trait("Scenario", "BE-015")]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, "image/png")]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, "image/jpeg")]
    [InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46, 1, 0, 0, 0, 0x57, 0x45, 0x42, 0x50 }, "image/webp")]
    [InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46, 1, 0, 0, 0, 0x57, 0x41, 0x56, 0x45 }, null)]
    [InlineData(new byte[] { 0x4D, 0x5A, 0x90, 0x00 }, null)]
    [InlineData(new byte[] { 0x89, 0x50 }, null)]
    public void FileType_IsReadFromTheFirstBytes(byte[] content, string? expected)
    {
        Assert.Equal(expected, FileService.DetectImageType(content));
    }

    [Fact]
    [Trait("Scenario", "BE-014")]
    public void AuditChanges_Above32Kilobytes_AreTruncatedPerFieldWithAMarker()
    {
        var changes = new Dictionary<string, (object? Old, object? New)>
        {
            ["note"] = (null, new string('x', AuditInterceptor.MaxChangesBytes)),
            ["name"] = ("a", "b"),
        };

        var json = AuditInterceptor.Serialize(changes)!;

        Assert.True(json.Length < 2000);
        Assert.Contains("truncated", json, StringComparison.Ordinal);
        Assert.Contains("\"new\":\"b\"", json, StringComparison.Ordinal);
    }
}
