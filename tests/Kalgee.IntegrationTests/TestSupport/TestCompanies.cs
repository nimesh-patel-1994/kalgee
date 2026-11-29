using Kalgee.Domain.Companies;
using Kalgee.Domain.Tax;

namespace Kalgee.IntegrationTests.TestSupport;

/// <summary>Dummy companies with made-up numbers that pass the GSTIN checksum.</summary>
public static class TestCompanies
{
    /// <summary>A valid GSTIN for the state and PAN, registration number 1.</summary>
    public static string Gstin(string stateCode, string pan)
    {
        var first14 = stateCode + pan + "1Z";
        return first14 + Domain.Tax.Gstin.CheckCharacter(first14);
    }

    public static Company New(string name, CompanyStatus status, string stateCode, string pan) => new(
        new CompanyProfile(name, "1 Sample Street", null, "Sample City", "380001", "office@example.test", "+919800000000"),
        Domain.Tax.Gstin.Parse(Gstin(stateCode, pan), out _)!,
        status);
}
