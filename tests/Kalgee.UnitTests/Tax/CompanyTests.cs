using Kalgee.Domain.Companies;
using Kalgee.Domain.Tax;

namespace Kalgee.UnitTests.Tax;

/// <summary>State code, status transitions and soft delete of a company (TS-005).</summary>
public sealed class CompanyTests
{
    [Fact]
    [Trait("Scenario", "BE-T-065")]
    public void NewCompany_TakesPanAndStateCodeFromTheGstin()
    {
        var company = Create(CompanyStatus.Trial);

        Assert.Equal("24", company.StateCode);
        Assert.Equal("AAAAA0000A", company.Pan);

        company.Register(Gstin.Parse("27AAPFU0939F1ZV", out _)!);

        Assert.Equal(("27AAPFU0939F1ZV", "AAPFU0939F", "27"), (company.Gstin, company.Pan, company.StateCode));
    }

    [Theory]
    [Trait("Scenario", "BE-T-062")]
    [InlineData(CompanyStatus.Trial)]
    [InlineData(CompanyStatus.Active)]
    [InlineData(CompanyStatus.Expired)]
    public void SuspendThenReactivate_ReturnsToThePreviousStatus(CompanyStatus status)
    {
        var company = Create(status);

        Assert.False(company.TryReactivate(status));
        Assert.True(company.TrySuspend());
        Assert.False(company.TrySuspend());
        Assert.False(company.TryReactivate(CompanyStatus.Suspended));
        Assert.True(company.TryReactivate(status));
        Assert.Equal(status, company.Status);
    }

    [Fact]
    [Trait("Scenario", "BE-T-064")]
    public void Delete_KeepsTheFirstTime()
    {
        var company = Create(CompanyStatus.Active);
        var first = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);

        company.Delete(first);
        company.Delete(first.AddDays(1));

        Assert.Equal(first, company.DeletedAt);
    }

    private static Company Create(CompanyStatus status) => new(
        new CompanyProfile("Acme", "1 Sample Street", null, "Sample City", "380001", "office@example.test", "+919800000000"),
        Gstin.Parse("24AAAAA0000A1Z8", out _)!,
        status);
}
