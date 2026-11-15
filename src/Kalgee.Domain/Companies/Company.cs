using Kalgee.Domain.Common;

namespace Kalgee.Domain.Companies;

public enum CompanyStatus
{
    Trial,
    Active,
    Suspended,
}

/// <summary>Tenant root. Stub for WB-1.1.1: only id, name and status; the rest arrives in WB-1.1.4.</summary>
public sealed class Company : AuditedEntity
{
    public Company(string name, CompanyStatus status)
    {
        Name = name;
        Status = status;
    }

    public string Name { get; set; }

    public CompanyStatus Status { get; set; }
}
