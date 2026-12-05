using System.Text.RegularExpressions;

namespace Kalgee.ArchitectureTests;

/// <summary>BE-003 (SD-105): <c>IgnoreQueryFilters()</c> is allowed only in classes marked <c>[AllowCrossTenantQuery]</c>.</summary>
public partial class TenantRulesTests
{
    [Fact]
    [Trait("Scenario", "BE-003")]
    public void IgnoreQueryFilters_IsUsedOnlyInAllowListedClasses()
    {
        var sources = Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src"), "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(p => (Path: p, Text: File.ReadAllText(p)));

        Assert.Empty(FindViolations(sources));
    }

    [Fact]
    [Trait("Scenario", "BE-003")]
    public void FindViolations_UnmarkedClassUsingIgnoreQueryFilters_IsReported()
    {
        var bad = ("Bad.cs", "class Bad { void M(IQueryable<int> q) => q.IgnoreQueryFilters(); }");
        var good = ("Good.cs", "[AllowCrossTenantQuery(\"auth lookup\")] class Good { void M(IQueryable<int> q) => q.IgnoreQueryFilters(); }");

        Assert.Equal(["Bad.cs"], FindViolations([bad, good]));
    }

    /// <summary>The company secrets share the platform table, so every call names its scope through the helper (BE-REV-025).</summary>
    [Fact]
    [Trait("Scenario", "BE-REV-025")]
    public void SecretStore_IsCalledWithAScopeOfSecretScopesOrThePlatform()
    {
        var calls = Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src"), "*.cs", SearchOption.AllDirectories)
            .SelectMany(p => SecretCall().Matches(File.ReadAllText(p)).Select(m => (Path: p, Scope: m.Groups["scope"].Value)))
            .ToList();

        Assert.NotEmpty(calls);
        Assert.DoesNotContain(calls, c => !c.Scope.StartsWith("SecretScopes.", StringComparison.Ordinal) && c.Scope != "SecretValue.PlatformScope");
    }

    [GeneratedRegex(@"(?:[sS]ecrets|ISecretStore>\(\))\s*\.\s*(?:SetAsync|ListAsync|ReadAsync)\(\s*(?<scope>[^,)]*\)?)")]
    private static partial Regex SecretCall();

    private static List<string> FindViolations(IEnumerable<(string Path, string Text)> sources) =>
        sources.Where(s => IgnoreCall().IsMatch(s.Text) && !s.Text.Contains("[AllowCrossTenantQuery(", StringComparison.Ordinal))
            .Select(s => s.Path)
            .ToList();

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Kalgee.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Kalgee.sln not found above the test output folder.");
    }

    [GeneratedRegex(@"\.IgnoreQueryFilters\s*\(")]
    private static partial Regex IgnoreCall();
}
