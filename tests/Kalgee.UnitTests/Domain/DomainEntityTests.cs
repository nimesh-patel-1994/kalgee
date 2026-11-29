using Kalgee.Domain.Common;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Tax;

namespace Kalgee.UnitTests.Domain;

/// <summary>Domain behaviour of WB-1.1.1: entity identity, audit stamping and the Company stub (BE-T-003 at unit level).</summary>
public sealed class DomainEntityTests
{
    private static readonly DateTimeOffset T1 = new(2026, 11, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset T2 = T1.AddHours(2);

    private static Company NewCompany(string name, CompanyStatus status) => new(
        new CompanyProfile(name, "1 Sample Street", null, "Sample City", "380001", "office@example.test", "+919800000000"),
        Gstin.Parse("24AAAAA0000A1Z8", out _)!,
        status);

    [Fact]
    public void Company_Created_KeepsNameStatusAndGetsVersion7Id()
    {
        var company = NewCompany("Acme", CompanyStatus.Trial);

        Assert.Equal("Acme", company.Name);
        Assert.Equal(CompanyStatus.Trial, company.Status);
        Assert.Equal(7, company.Id.Version);
        Assert.Equal(0u, company.Version);
    }

    [Fact]
    public void Company_TwoInstances_HaveDifferentIds()
    {
        Assert.NotEqual(NewCompany("A", CompanyStatus.Active).Id, NewCompany("B", CompanyStatus.Active).Id);
    }

    [Fact]
    public void Company_NameAndStatusChanged_AreStored()
    {
        var company = NewCompany("Acme", CompanyStatus.Trial);

        company.Apply(company.Profile with { Name = "Acme Ltd" });
        company.TrySuspend();

        Assert.Equal("Acme Ltd", company.Name);
        Assert.Equal(CompanyStatus.Suspended, company.Status);
    }

    [Fact]
    public void Stamp_NewEntity_SetsCreatedAndUpdatedFields()
    {
        var user = Guid.NewGuid();
        var company = NewCompany("Acme", CompanyStatus.Active);

        company.Stamp(T1, user, isNew: true);

        Assert.Equal(T1, company.CreatedAt);
        Assert.Equal(user, company.CreatedBy);
        Assert.Equal(T1, company.UpdatedAt);
        Assert.Equal(user, company.UpdatedBy);
    }

    [Fact]
    public void Stamp_LaterUpdate_ChangesOnlyUpdatedFields()
    {
        var creator = Guid.NewGuid();
        var editor = Guid.NewGuid();
        var company = NewCompany("Acme", CompanyStatus.Active);
        company.Stamp(T1, creator, isNew: true);

        company.Stamp(T2, editor, isNew: false);

        Assert.Equal(T1, company.CreatedAt);
        Assert.Equal(creator, company.CreatedBy);
        Assert.Equal(T2, company.UpdatedAt);
        Assert.Equal(editor, company.UpdatedBy);
    }

    [Fact]
    public void Stamp_NoUser_StoresNullUser()
    {
        var company = NewCompany("Acme", CompanyStatus.Active);

        company.Stamp(T1, null, isNew: true);

        Assert.Null(company.CreatedBy);
        Assert.Null(company.UpdatedBy);
    }
}
