using Kalgee.Domain.Companies;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kalgee.Infrastructure.Persistence.Configurations;

internal sealed class CompanyConfiguration : IEntityTypeConfiguration<Company>
{
    private static string ToDb(CompanyStatus status) => status switch
    {
        CompanyStatus.Trial => "trial",
        CompanyStatus.Active => "active",
        CompanyStatus.Suspended => "suspended",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };

    public void Configure(EntityTypeBuilder<Company> builder)
    {
        builder.ToTable("companies", t => t.HasCheckConstraint("ck_companies_status", "status in ('trial', 'active', 'suspended')"));
        builder.ConfigureEntity();
        builder.Property(c => c.Name).HasMaxLength(200).IsRequired();
        builder.Property(c => c.Status).HasConversion(
            s => ToDb(s),
            s => Enum.Parse<CompanyStatus>(s, true)).HasMaxLength(20).IsRequired();
    }
}
